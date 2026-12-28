using Aw.Sindri.Core.Launch;
using Xunit;

namespace Aw.Sindri.Testing.Launch;

/// <summary>What every <see cref="IAgentProcesses"/> does with process 10, started at 100, that runs "npm run dev".</summary>
public abstract class AgentProcessesContract
{
    /// <summary>The processes, with that one running.</summary>
    protected abstract IAgentProcesses Processes { get; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void A_process_is_named_by_its_id_and_its_start_time() =>
        Expect.Equal("True False False", $"{Processes.Runs(10, 100, Token)} {Processes.Runs(10, 999, Token)} {Processes.Runs(11, 100, Token)}");

    [Fact]
    public void A_later_process_under_the_same_id_is_not_asked_to_end()
    {
        Processes.AskToEnd(10, 999, Token);

        Expect.True(Processes.Runs(10, 100, Token));
    }

    [Fact]
    public void An_agent_that_is_asked_to_end_ends()
    {
        Processes.AskToEnd(10, 100, Token);

        Expect.True(!Processes.Runs(10, 100, Token));
    }

    [Fact]
    public void Its_commands_are_listed_and_those_of_a_process_that_is_gone_are_none()
    {
        Expect.Equal("npm run dev", string.Join('|', Processes.Commands(10, 100, Token) ?? []));
        Expect.Equal(string.Empty, string.Join('|', Processes.Commands(10, 999, Token) ?? []));
    }
}
