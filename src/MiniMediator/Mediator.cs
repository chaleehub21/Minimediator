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
