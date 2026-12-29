using Aw.Sindri.Host.Server;

namespace Aw.Sindri.Tests.Server;

/// <summary>The end of a stop that never ends (issue 7156).</summary>
public sealed class ShutdownDeadlineTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task An_armed_deadline_names_the_step_and_ends_the_process_with_the_stops_code()
    {
        using var log = new StringWriter();
        var ended = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var deadline = new ShutdownDeadline(TimeSpan.FromMilliseconds(1), ended.SetResult, log) { Step = "disposing the services" };

        deadline.Arm(3);
        var code = await ended.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(3, code);
        Assert.Contains("still disposing the services", log.ToString(), StringComparison.Ordinal);
    }
}
