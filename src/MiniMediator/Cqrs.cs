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
