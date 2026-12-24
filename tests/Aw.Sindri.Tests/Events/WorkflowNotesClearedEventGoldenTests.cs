using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;

namespace Aw.Sindri.Tests.Events;

/// <summary>The ledger payload of 'workflow.notes.cleared' (issue 5368), pinned as a golden, and what a stream client sees of it: the run, never who cleared it.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowNotesClearedEventGoldenTests
{
    private static readonly WorkflowNotesClearedPayload _payload = new(WorkflowRunId.From("nightly@3:12"), Through: 41, "human:cli");

    private readonly SliceHarness _h = new();

    [Fact]
    public void The_ledger_payload_equals_its_golden()
    {
        var json = ApiGolden.Reindent(_h.Events.Entry(EventTypes.WorkflowNotesCleared, _payload, "key", A.FirstItemId.Value).Envelope.Payload);

        Golden.Match(json, typeof(WorkflowNotesClearedEventGoldenTests).Assembly, "Golden/ledger/workflow.notes.cleared.json", Normalization.None);
    }

    [Fact]
    public void The_event_is_public_under_its_key_shape_and_refreshes_needs_you()
    {
        var entry = Assert.Single(EventCatalog.All, static e => e.Type == EventTypes.WorkflowNotesCleared);

        Assert.True(entry.Public);
        Assert.Equal(typeof(WorkflowNotesClearedPublic), entry.PublicPayload);
        Assert.Equal("workflow.notes.cleared:<run id>:<note sequence>[:<selection hash>]", entry.KeyShape);
        Assert.Equal([ApiViews.NeedsYou], entry.Invalidates, StringComparer.Ordinal);
    }

    [Fact]
    public void A_stream_client_gets_the_run_only()
    {
        var entry = _h.Events.Entry(EventTypes.WorkflowNotesCleared, _payload, "key", A.FirstItemId.Value);
        var row = new LedgerEvent(Sequence: 1, Epoch: 1, entry.Envelope, entry.IdempotencyKey, entry.Item);

        var shown = PublicEvents.For(row, SliceHarness.Json, new PassThroughScrubber(), includeNonPublic: false).Value;

        Assert.NotNull(shown);
        Assert.Equal(["run"], shown.Payload.EnumerateObject().Select(static p => p.Name), StringComparer.Ordinal);
    }
}
