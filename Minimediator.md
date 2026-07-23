# MiniMediator — In-process mediator for .NET 8 (MediatR replacement)

**Goal for the agent:** create the library described below exactly as specified. It is a small,
from-scratch in-process mediator (request/handler + notifications + pipeline behaviors) — a license-clean
stand-in for the parts of MediatR most projects use. Reimplements a well-known pattern; does **not** copy
MediatR source.

**Constraints**
- Target: .NET 8, C# 12, nullable enabled.
- Only dependency: `Microsoft.Extensions.DependencyInjection.Abstractions` (MIT).
- Namespace `MiniMediator` throughout (safe to rename via single find/replace).
- Create the five files below with the exact contents given. Do not add extra files unless asked.
- After creating, run `dotnet build` and fix only compile errors — do not change the design.

Create these files:
- `MiniMediator/Contracts.cs`
- `MiniMediator/Cqrs.cs` — CQRS naming layer (`ICommand`/`IQuery` + handlers) over `IRequest`
- `MiniMediator/Mediator.cs`
- `MiniMediator/DependencyInjection.cs`
- `MiniMediator/README.md` (usage; contents at the end of this document)

---

## File: `MiniMediator/Contracts.cs`

```csharp
namespace MiniMediator;

/// <summary>Marker for a request that returns a response of type <typeparamref name="TResponse"/>.</summary>
public interface IRequest<out TResponse> { }

/// <summary>Marker for a request that returns nothing (represented by <see cref="Unit"/>).</summary>
public interface IRequest : IRequest<Unit> { }

/// <summary>Handles a request of type <typeparamref name="TRequest"/> and returns <typeparamref name="TResponse"/>.</summary>
public interface IRequestHandler<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
}

/// <summary>Convenience handler for requests without a meaningful return value.</summary>
public interface IRequestHandler<in TRequest> : IRequestHandler<TRequest, Unit>
    where TRequest : IRequest<Unit>
{
}

/// <summary>Marker for a notification (published to zero-to-many handlers).</summary>
public interface INotification { }

/// <summary>Handles a published <typeparamref name="TNotification"/>.</summary>
public interface INotificationHandler<in TNotification>
    where TNotification : INotification
{
    Task Handle(TNotification notification, CancellationToken cancellationToken);
}

/// <summary>Represents the continuation (the inner handler, or the next behavior) in the pipeline.</summary>
public delegate Task<TResponse> RequestHandlerDelegate<TResponse>();

/// <summary>
/// Cross-cutting middleware wrapped around request handling (logging, validation,
/// transactions, etc.). Behaviors execute in registration order (first registered = outermost).
/// </summary>
public interface IPipelineBehavior<in TRequest, TResponse>
    where TRequest : notnull
{
    Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
}

/// <summary>Sends requests to a single handler.</summary>
public interface ISender
{
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);
    Task<object?> Send(object request, CancellationToken cancellationToken = default);
}

/// <summary>Publishes notifications to any number of handlers.</summary>
public interface IPublisher
{
    Task Publish(object notification, CancellationToken cancellationToken = default);
    Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
        where TNotification : INotification;
}

/// <summary>Combined sender + publisher. Inject this (or <see cref="ISender"/>) into endpoints/services.</summary>
public interface IMediator : ISender, IPublisher { }

/// <summary>A void-like unit value, since generics cannot use <c>void</c> as a type argument.</summary>
public readonly struct Unit : IEquatable<Unit>
{
    public static readonly Unit Value = default;
    public static readonly Task<Unit> Task = System.Threading.Tasks.Task.FromResult(Value);

    public bool Equals(Unit other) => true;
    public override bool Equals(object? obj) => obj is Unit;
    public override int GetHashCode() => 0;
    public override string ToString() => "()";
}
```

---

## File: `MiniMediator/Cqrs.cs`

CQRS naming layer. `ICommand`/`IQuery` derive from `IRequest`, and their handlers derive from
`IRequestHandler`, so the dispatcher and DI scanning need **no changes** — a command/query is just a
request with a clearer name. `ISender.Send(...)` still handles all of them; the optional extension
methods at the bottom (`.Command(...)` / `.Query(...)`) are pure sugar for readability.

```csharp
namespace MiniMediator;

// ---- Queries: reads (get). A query MUST return something, so there is no void variant. ----

/// <summary>A read/query request returning <typeparamref name="TResponse"/>. Use for get/list/search.</summary>
public interface IQuery<out TResponse> : IRequest<TResponse> { }

/// <summary>Handles an <see cref="IQuery{TResponse}"/>.</summary>
public interface IQueryHandler<in TQuery, TResponse> : IRequestHandler<TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
}

// ---- Commands: writes (create / update / delete). ----

/// <summary>A write/command returning a result (e.g. the new id). Use for create/update.</summary>
public interface ICommand<out TResponse> : IRequest<TResponse> { }

/// <summary>A write/command with no meaningful return value (returns <see cref="Unit"/>).</summary>
public interface ICommand : IRequest { }

/// <summary>Handles an <see cref="ICommand{TResponse}"/> that returns a result.</summary>
public interface ICommandHandler<in TCommand, TResponse> : IRequestHandler<TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
}

/// <summary>Handles an <see cref="ICommand"/> with no return value.</summary>
public interface ICommandHandler<in TCommand> : IRequestHandler<TCommand, Unit>
    where TCommand : ICommand
{
}

// ---- Optional sugar over ISender. Keeps ISender.Send as the general-purpose entry point. ----

public static class SenderCqrsExtensions
{
    public static Task<TResponse> Query<TResponse>(
        this ISender sender, IQuery<TResponse> query, CancellationToken cancellationToken = default)
        => sender.Send(query, cancellationToken);

    public static Task<TResponse> Command<TResponse>(
        this ISender sender, ICommand<TResponse> command, CancellationToken cancellationToken = default)
        => sender.Send(command, cancellationToken);

    public static Task<Unit> Command(
        this ISender sender, ICommand command, CancellationToken cancellationToken = default)
        => sender.Send(command, cancellationToken);
}
```

---

## File: `MiniMediator/Mediator.cs`

```csharp
using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;

namespace MiniMediator;

/// <summary>
/// Default <see cref="IMediator"/>. Stateless apart from a static type-wrapper cache;
/// resolves handlers and behaviors from the <see cref="IServiceProvider"/> it is constructed with
/// (i.e. the current DI scope), so register it as transient or scoped — never singleton.
/// </summary>
public sealed class Mediator : IMediator
{
    private static readonly ConcurrentDictionary<Type, RequestHandlerBase> RequestHandlers = new();
    private static readonly ConcurrentDictionary<Type, NotificationHandlerWrapper> NotificationHandlers = new();

    private readonly IServiceProvider _serviceProvider;

    public Mediator(IServiceProvider serviceProvider) => _serviceProvider = serviceProvider;

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var handler = (RequestHandlerWrapper<TResponse>)RequestHandlers.GetOrAdd(
            request.GetType(),
            static requestType =>
            {
                var wrapperType = typeof(RequestHandlerWrapperImpl<,>).MakeGenericType(requestType, typeof(TResponse));
                return (RequestHandlerBase)Activator.CreateInstance(wrapperType)!;
            });

        return handler.Handle(request, _serviceProvider, cancellationToken);
    }

    public async Task<object?> Send(object request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var handler = RequestHandlers.GetOrAdd(
            request.GetType(),
            static requestType =>
            {
                var requestInterface = Array.Find(
                    requestType.GetInterfaces(),
                    i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>))
                    ?? throw new ArgumentException(
                        $"{requestType} does not implement IRequest<TResponse>.", nameof(request));

                var responseType = requestInterface.GetGenericArguments()[0];
                var wrapperType = typeof(RequestHandlerWrapperImpl<,>).MakeGenericType(requestType, responseType);
                return (RequestHandlerBase)Activator.CreateInstance(wrapperType)!;
            });

        return await handler.Handle(request, _serviceProvider, cancellationToken).ConfigureAwait(false);
    }

    public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
        where TNotification : INotification
    {
        ArgumentNullException.ThrowIfNull(notification);
        return PublishCore(notification, cancellationToken);
    }

    public Task Publish(object notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (notification is not INotification)
            throw new ArgumentException($"{notification.GetType()} does not implement INotification.", nameof(notification));
        return PublishCore(notification, cancellationToken);
    }

    private Task PublishCore(object notification, CancellationToken cancellationToken)
    {
        var wrapper = NotificationHandlers.GetOrAdd(
            notification.GetType(),
            static notificationType =>
            {
                var wrapperType = typeof(NotificationHandlerWrapperImpl<>).MakeGenericType(notificationType);
                return (NotificationHandlerWrapper)Activator.CreateInstance(wrapperType)!;
            });

        return wrapper.Handle(notification, _serviceProvider, cancellationToken);
    }
}

// ---- Request wrappers: erase the concrete request type so Mediator stays non-generic ----

internal abstract class RequestHandlerBase
{
    public abstract Task<object?> Handle(object request, IServiceProvider sp, CancellationToken cancellationToken);
}

internal abstract class RequestHandlerWrapper<TResponse> : RequestHandlerBase
{
    public abstract Task<TResponse> Handle(IRequest<TResponse> request, IServiceProvider sp, CancellationToken cancellationToken);
}

internal sealed class RequestHandlerWrapperImpl<TRequest, TResponse> : RequestHandlerWrapper<TResponse>
    where TRequest : IRequest<TResponse>
{
    public override async Task<object?> Handle(object request, IServiceProvider sp, CancellationToken cancellationToken)
        => await Handle((IRequest<TResponse>)request, sp, cancellationToken).ConfigureAwait(false);

    public override Task<TResponse> Handle(IRequest<TResponse> request, IServiceProvider sp, CancellationToken cancellationToken)
    {
        Task<TResponse> HandlerCall() =>
            sp.GetRequiredService<IRequestHandler<TRequest, TResponse>>()
              .Handle((TRequest)request, cancellationToken);

        // Wrap the handler with each behavior. Reverse so the first-registered behavior is outermost.
        return sp.GetServices<IPipelineBehavior<TRequest, TResponse>>()
                 .Reverse()
                 .Aggregate(
                     (RequestHandlerDelegate<TResponse>)HandlerCall,
                     (next, behavior) => () => behavior.Handle((TRequest)request, next, cancellationToken))();
    }
}

// ---- Notification wrapper ----

internal abstract class NotificationHandlerWrapper
{
    public abstract Task Handle(object notification, IServiceProvider sp, CancellationToken cancellationToken);
}

internal sealed class NotificationHandlerWrapperImpl<TNotification> : NotificationHandlerWrapper
    where TNotification : INotification
{
    public override async Task Handle(object notification, IServiceProvider sp, CancellationToken cancellationToken)
    {
        // Sequential dispatch (like MediatR's default). Swap for Task.WhenAll if you want parallel.
        foreach (var handler in sp.GetServices<INotificationHandler<TNotification>>())
            await handler.Handle((TNotification)notification, cancellationToken).ConfigureAwait(false);
    }
}
```

---

## File: `MiniMediator/DependencyInjection.cs`

```csharp
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiniMediator;

public sealed class MediatorConfiguration
{
    internal List<Assembly> Assemblies { get; } = new();
    internal List<(Type ServiceType, Type ImplementationType)> Behaviors { get; } = new();

    /// <summary>Lifetime for the mediator and the scanned handlers. Transient by default.</summary>
    public ServiceLifetime Lifetime { get; set; } = ServiceLifetime.Transient;

    public MediatorConfiguration RegisterServicesFromAssembly(Assembly assembly)
    {
        Assemblies.Add(assembly);
        return this;
    }

    public MediatorConfiguration RegisterServicesFromAssemblyContaining<TMarker>()
        => RegisterServicesFromAssembly(typeof(TMarker).Assembly);

    public MediatorConfiguration RegisterServicesFromAssemblyContaining(Type marker)
        => RegisterServicesFromAssembly(marker.Assembly);

    /// <summary>Add a closed pipeline behavior, e.g. AddBehavior(typeof(IPipelineBehavior&lt;Foo,Bar&gt;), typeof(FooBehavior)).</summary>
    public MediatorConfiguration AddBehavior(Type serviceType, Type implementationType)
    {
        Behaviors.Add((serviceType, implementationType));
        return this;
    }

    /// <summary>Add an open-generic behavior applied to every request, e.g. AddOpenBehavior(typeof(LoggingBehavior&lt;,&gt;)).</summary>
    public MediatorConfiguration AddOpenBehavior(Type openBehaviorType)
    {
        Behaviors.Add((typeof(IPipelineBehavior<,>), openBehaviorType));
        return this;
    }
}

public static class MediatorServiceCollectionExtensions
{
    public static IServiceCollection AddMediator(
        this IServiceCollection services,
        Action<MediatorConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var config = new MediatorConfiguration();
        configure(config);

        if (config.Assemblies.Count == 0)
            throw new InvalidOperationException(
                "No assemblies registered. Call RegisterServicesFromAssembly / RegisterServicesFromAssemblyContaining.");

        var lifetime = config.Lifetime;

        services.TryAdd(new ServiceDescriptor(typeof(IMediator), typeof(Mediator), lifetime));
        services.TryAdd(new ServiceDescriptor(typeof(ISender), sp => sp.GetRequiredService<IMediator>(), lifetime));
        services.TryAdd(new ServiceDescriptor(typeof(IPublisher), sp => sp.GetRequiredService<IMediator>(), lifetime));

        // Behaviors are order-sensitive, so register them first (and let duplicates through).
        foreach (var (serviceType, implementationType) in config.Behaviors)
            services.Add(new ServiceDescriptor(serviceType, implementationType, lifetime));

        foreach (var assembly in config.Assemblies.Distinct())
            ScanAssembly(services, assembly, lifetime);

        return services;
    }

    private static void ScanAssembly(IServiceCollection services, Assembly assembly, ServiceLifetime lifetime)
    {
        foreach (var type in assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface || type.IsGenericTypeDefinition)
                continue;

            foreach (var iface in type.GetInterfaces())
            {
                if (!iface.IsGenericType)
                    continue;

                var definition = iface.GetGenericTypeDefinition();
                if (definition == typeof(IRequestHandler<,>) || definition == typeof(INotificationHandler<>))
                {
                    // Notification handlers use Add (many per notification); request handlers are effectively one.
                    services.Add(new ServiceDescriptor(iface, type, lifetime));
                }
            }
        }
    }
}
```

---

## File: `MiniMediator/README.md`

Create this file with the usage documentation below (verbatim).

````markdown
# MiniMediator

A small, from-scratch in-process mediator for .NET 8 — a MIT-friendly stand-in for the
request/handler + pipeline-behavior parts of MediatR. One dependency:
`Microsoft.Extensions.DependencyInjection.Abstractions`.

## Register

```csharp
builder.Services.AddMediator(cfg =>
{
    cfg.RegisterServicesFromAssemblyContaining<Program>();
    cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));   // optional
    // cfg.Lifetime = ServiceLifetime.Scoped;          // default is Transient
});
```

## Request + handler

```csharp
public sealed record GetUserById(int Id) : IRequest<UserDto>;

public sealed class GetUserByIdHandler : IRequestHandler<GetUserById, UserDto>
{
    private readonly IUserRepository _repo;
    public GetUserByIdHandler(IUserRepository repo) => _repo = repo;

    public async Task<UserDto> Handle(GetUserById request, CancellationToken ct)
        => await _repo.GetAsync(request.Id, ct);
}
```

Command with no return value — use `IRequest` (returns `Unit`):

```csharp
public sealed record DeleteUser(int Id) : IRequest;

public sealed class DeleteUserHandler : IRequestHandler<DeleteUser>
{
    public async Task<Unit> Handle(DeleteUser request, CancellationToken ct)
    {
        // ... delete ...
        return Unit.Value;
    }
}
```

## Commands & queries (CQRS naming)

`IQuery`/`ICommand` are just `IRequest` with clearer intent — reads vs writes. They dispatch the
exact same way, so `ISender.Send(...)` still works for everything; use whichever name documents the
operation best. No extra registration needed — the scanner picks up their handlers automatically.

**Query — reads (get/list/search).** Always returns a value:

```csharp
public sealed record GetUserById(int Id) : IQuery<UserDto>;

public sealed class GetUserByIdHandler : IQueryHandler<GetUserById, UserDto>
{
    private readonly IUserRepository _repo;
    public GetUserByIdHandler(IUserRepository repo) => _repo = repo;

    public async Task<UserDto> Handle(GetUserById query, CancellationToken ct)
        => await _repo.GetAsync(query.Id, ct);
}
```

**Command that returns a result — create/update** (e.g. the new id):

```csharp
public sealed record CreateUser(string Name, string Email) : ICommand<int>;

public sealed class CreateUserHandler : ICommandHandler<CreateUser, int>
{
    private readonly IUserRepository _repo;
    public CreateUserHandler(IUserRepository repo) => _repo = repo;

    public async Task<int> Handle(CreateUser command, CancellationToken ct)
        => await _repo.CreateAsync(command.Name, command.Email, ct);   // returns new id
}
```

**Command with no return value — delete** (returns `Unit`):

```csharp
public sealed record DeleteUser(int Id) : ICommand;

public sealed class DeleteUserHandler : ICommandHandler<DeleteUser>
{
    public async Task<Unit> Handle(DeleteUser command, CancellationToken ct)
    {
        // ... delete ...
        return Unit.Value;
    }
}
```

**Dispatch.** All three go through the same sender. Plain `Send` works, or use the optional
`.Query(...)` / `.Command(...)` sugar for readability:

```csharp
var user  = await _sender.Send(new GetUserById(id), ct);        // general-purpose
var user2 = await _sender.Query(new GetUserById(id), ct);       // reads as a query
var newId = await _sender.Command(new CreateUser("Ann", "a@x.co"), ct);
await _sender.Command(new DeleteUser(id), ct);
```

Rule of thumb: `IQuery` = get/read (must return something), `ICommand` = create/update/delete.
Reach for plain `IRequest` only when an operation doesn't clearly fit either bucket.

## FastEndpoints endpoint

Inject `ISender` via the constructor (FastEndpoints resolves endpoints from DI):

```csharp
using FastEndpoints;
using MiniMediator;

public sealed class GetUserEndpoint : Endpoint<GetUserRequest, UserDto>
{
    private readonly ISender _sender;
    public GetUserEndpoint(ISender sender) => _sender = sender;

    public override void Configure()
    {
        Get("/users/{id}");
        AllowAnonymous();
    }

    public override async Task HandleAsync(GetUserRequest req, CancellationToken ct)
    {
        var user = await _sender.Send(new GetUserById(req.Id), ct);
        await SendAsync(user, cancellation: ct);
    }
}
```

## Multiple handlers in one endpoint

`Send` always resolves **exactly one** handler per request type — that is the point of the
mediator pattern. "An endpoint with multiple handlers" therefore means one of two things:

### A) One endpoint that dispatches several different requests

Each `Send` still goes to its own single handler; the endpoint just orchestrates them:

```csharp
public override async Task HandleAsync(GetUserRequest req, CancellationToken ct)
{
    var user   = await _sender.Send(new GetUserById(req.Id), ct);
    var orders = await _sender.Send(new GetOrdersForUser(req.Id), ct);
    var wallet = await _sender.Send(new GetWalletBalance(req.Id), ct);

    await SendAsync(new UserProfileDto(user, orders, wallet), cancellation: ct);
}
```

If those requests are independent you can run them concurrently:

```csharp
var userTask   = _sender.Send(new GetUserById(req.Id), ct);
var ordersTask = _sender.Send(new GetOrdersForUser(req.Id), ct);
var walletTask = _sender.Send(new GetWalletBalance(req.Id), ct);
await Task.WhenAll(userTask, ordersTask, walletTask);

await SendAsync(new UserProfileDto(userTask.Result, ordersTask.Result, walletTask.Result), cancellation: ct);
```

**Caveat:** do not share one scoped `DbContext` across concurrent `Send` calls — EF Core's
`DbContext` is not thread-safe. Either keep those calls sequential, or give each handler its own
scope/context.

### B) One trigger, many reactions → use a notification, not a request

If you want a single event to invoke several handlers (e.g. after creating a user: send email,
write audit log, warm cache), publish an `INotification`. All registered handlers run:

```csharp
public sealed record UserCreated(int UserId) : INotification;

public sealed class SendWelcomeEmail  : INotificationHandler<UserCreated> { /* ... */ }
public sealed class WriteAuditLog     : INotificationHandler<UserCreated> { /* ... */ }
public sealed class WarmProfileCache  : INotificationHandler<UserCreated> { /* ... */ }

// In the endpoint (inject IPublisher, or IMediator to get both Send + Publish):
await _publisher.Publish(new UserCreated(user.Id), ct);   // all three handlers run
```

### Don't register two handlers for the same request

Registering two `IRequestHandler<GetUserById, UserDto>` implementations does **not** fan out.
`Send` calls `GetRequiredService`, which returns the **last one registered** and silently ignores
the other — a common source of "why is my other handler never hit?" bugs. If you need multiple
reactions to the same input, use `Publish` (option B). To catch accidental duplicates at startup,
add a guard after `AddMediator`:

```csharp
var dupes = builder.Services
    .Where(d => d.ServiceType.IsGenericType &&
                d.ServiceType.GetGenericTypeDefinition() == typeof(IRequestHandler<,>))
    .GroupBy(d => d.ServiceType)
    .Where(g => g.Count() > 1)
    .Select(g => g.Key.ToString())
    .ToList();

if (dupes.Count > 0)
    throw new InvalidOperationException(
        "Multiple handlers registered for the same request: " + string.Join(", ", dupes));
```

## Pipeline behavior

```csharp
public sealed class LoggingBehavior<TRequest, TResponse>
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ILogger<LoggingBehavior<TRequest, TResponse>> _log;
    public LoggingBehavior(ILogger<LoggingBehavior<TRequest, TResponse>> log) => _log = log;

    public async Task<TResponse> Handle(
        TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        _log.LogInformation("Handling {Request}", typeof(TRequest).Name);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var response = await next();
        _log.LogInformation("Handled {Request} in {Elapsed}ms", typeof(TRequest).Name, sw.ElapsedMilliseconds);
        return response;
    }
}
```

Behaviors run in registration order (first registered = outermost).

## Notifications

```csharp
public sealed record UserRegistered(int UserId) : INotification;

public sealed class SendWelcomeEmail : INotificationHandler<UserRegistered>
{
    public Task Handle(UserRegistered n, CancellationToken ct) { /* ... */ return Task.CompletedTask; }
}

await _mediator.Publish(new UserRegistered(user.Id), ct);
```

## Notes

- The mediator must be transient or scoped (never singleton) so it captures the request-scoped
  `IServiceProvider` — scoped handlers (e.g. `DbContext`) then resolve correctly.
- Notification dispatch is sequential; change the loop in `NotificationHandlerWrapperImpl` to
  `Task.WhenAll(...)` for parallel handlers.
- `IQuery`/`ICommand` are naming conventions over `IRequest`; they need no special dispatch or
  registration and share the same one-handler-per-request rule.
- Not included: streaming requests, pre/post processors, exception handlers — add as needed.
````

---

## Acceptance checklist for the agent

1. All five files created with the exact contents above.
2. Solution references `Microsoft.Extensions.DependencyInjection.Abstractions` (no other new deps).
3. `dotnet build` succeeds with nullable enabled and no warnings-as-errors from this code.
4. A smoke test passes: register `AddMediator(cfg => cfg.RegisterServicesFromAssemblyContaining<Program>())`,
   define one `IQuery<T>` + `IQueryHandler` and one `ICommand<T>` + `ICommandHandler`, resolve `ISender`,
   dispatch each via `Send` (and via `.Query`/`.Command`), and assert the responses.
5. Do not alter the dispatch design (cached wrappers, `Reverse().Aggregate` behavior composition,
   transient/scoped mediator lifetime). `ICommand`/`IQuery` must remain thin interfaces deriving from
   `IRequest` — do not give them a separate dispatch path.
