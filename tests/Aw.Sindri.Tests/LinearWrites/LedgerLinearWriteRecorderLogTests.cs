using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Server;

namespace Aw.Sindri.Tests.LinearWrites;

/// <summary>A Linear write whose event the ledger did not take is answered as applied by every caller (#5485), so the recorder's log line is the only trace of it: the event type, the issue or project, the sender and the error.</summary>
[Lane(TestLane.Unit)]
public sealed class LedgerLinearWriteRecorderLogTests
{
    private readonly SliceHarness _slice = new();
    private readonly ListLogger<LedgerLinearWriteRecorder> _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private LedgerLinearWriteRecorder Recorder(HeldLease held) => new(_slice.Store, held, _slice.Events, _slice.Callers, _log);

    [Fact]
    public async Task A_record_that_fails_logs_the_event_the_issue_the_sender_and_the_error()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Launched().InRepo("web").Build());

        var failed = await Recorder(new HeldLease()).Record(new LinearWrite(EventTypes.LinearIssueChanged, "ENG", "ENG-12", ClientId: null, "state"), Token);

        Assert.Equal("SND-API-001", failed?.Code);
        var line = Assert.Single(_log.Lines);
        Assert.StartsWith("Linear has the write but its event was not recorded: linear.issue.changed on ENG-12 by " + _slice.Callers.Current!.Actor + " failed with SND-API-001", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_project_record_that_fails_logs_the_project()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());

        _ = await Recorder(new HeldLease()).RecordProject(new LinearProjectWrite("linear.project.changed", "linear:project/p1", ClientId: null, "name"), Token);

        Assert.Contains("linear.project.changed on linear:project/p1 by human:", Assert.Single(_log.Lines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_record_the_ledger_took_logs_nothing()
    {
        _ = await _slice.HoldLease();
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());

        var failed = await Recorder(_slice.Held).Record(new LinearWrite(EventTypes.LinearIssueChanged, "ENG", "ENG-12", ClientId: null, "state"), Token);

        Assert.Null(failed);
        Assert.Empty(_log.Lines);
    }
}
