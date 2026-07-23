using Microsoft.Extensions.DependencyInjection;
using MiniMediator;
using Xunit;

namespace MiniMediator.Tests;

public sealed record GetGreetingQuery(string Name) : IQuery<string>;

public sealed class GetGreetingQueryHandler : IQueryHandler<GetGreetingQuery, string>
{
    public Task<string> Handle(GetGreetingQuery query, CancellationToken cancellationToken)
        => Task.FromResult($"Hello, {query.Name}!");
}

public sealed record CreateItemCommand(string Name) : ICommand<int>;

public sealed class CreateItemCommandHandler : ICommandHandler<CreateItemCommand, int>
{
    public Task<int> Handle(CreateItemCommand command, CancellationToken cancellationToken)
        => Task.FromResult(42);
}

public class MediatorSmokeTests
{
    private static ISender BuildSender()
    {
        var services = new ServiceCollection();
        services.AddMediator(cfg =>
            cfg.RegisterServicesFromAssemblyContaining<MediatorSmokeTests>());
        return services.BuildServiceProvider().GetRequiredService<ISender>();
    }

    [Fact]
    public async Task Send_dispatches_query_to_its_handler()
    {
        var sender = BuildSender();

        var result = await sender.Send(new GetGreetingQuery("Ada"));

        Assert.Equal("Hello, Ada!", result);
    }

    [Fact]
    public async Task Query_extension_dispatches_to_the_same_handler_as_Send()
    {
        var sender = BuildSender();

        var result = await sender.Query(new GetGreetingQuery("Ada"));

        Assert.Equal("Hello, Ada!", result);
    }

    [Fact]
    public async Task Send_dispatches_command_to_its_handler()
    {
        var sender = BuildSender();

        var result = await sender.Send(new CreateItemCommand("Widget"));

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task Command_extension_dispatches_to_the_same_handler_as_Send()
    {
        var sender = BuildSender();

        var result = await sender.Command(new CreateItemCommand("Widget"));

        Assert.Equal(42, result);
    }
}
