using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.SessionExit;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>An end by a closed terminal is recorded as one, unless Sindri closed it (issue 7063).</summary>
[Lane(TestLane.Unit)]
public sealed class ClosedTerminalTests
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]   // Sindri's own stop of the session
    public async Task A_closed_terminal_counts_only_when_Sindri_did_not_close_it(bool stopping, bool recorded)
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new SessionHarness();
        await harness.Started();
        harness.Liveness.Stopping(A.FirstLaunchId, stopping);

        var ended = await harness.Events().Exit(new SessionEnded(A.FirstLaunchId, SessionEndReason.Exit, 0) { TerminalClosed = true }, new LaunchSecret(FakeLaunchFiles.DefaultProof), reported: null, new RecordingUsageSampler(harness), ct);

        Assert.True(ended.IsSuccess, ended.IsError ? ended.Error.ToString() : null);
        var written = Assert.Single(harness.Views.Slice.Store.Events, static e => string.Equals(e.Envelope.Type, EventTypes.SessionEnded, StringComparison.Ordinal));
        await harness.Views.Apply([written]);
        var row = (await new LaunchViews(harness.Views.Views).Get(A.FirstLaunchId, ct)).Value;
        Assert.Equal(recorded, row?.Ended?.TerminalClosed);
    }
}
