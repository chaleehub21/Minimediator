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
