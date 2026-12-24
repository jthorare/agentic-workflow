using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Models;

namespace Aw.Sindri.Tests.Models;

/// <summary>A notify node's note becomes one 'workflow.notify' event; posting the same note again adds nothing.</summary>
[Lane(TestLane.Unit)]
public sealed class LedgerNotifyPortTests
{
    private static readonly WorkflowRunId _run = WorkflowRunId.From("nightly@3:12");
    private static readonly NodeId _node = NodeId.From("notify");

    private readonly SliceHarness _h = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private LedgerNotifyPort Port() => new(_h.Store, _h.Held, _h.Events, _h.Callers, _h.Profiles);

    [Fact]
    public async Task A_post_appends_one_event_with_the_run_node_title_and_body()
    {
        _ = await _h.HoldLease();

        var posted = await Port().Post(_run, _node, item: null, "Drifted", "2 contracts changed", Token);

        Assert.True(posted.IsSuccess);
        var recorded = Assert.Single(_h.Store.Events);
        Assert.Equal(EventTypes.WorkflowNotify, recorded.Envelope.Type);
        var payload = JsonNode.Parse(recorded.Envelope.Payload)!;
        Assert.Equal("nightly@3:12", payload["run"]!.GetValue<string>());
        Assert.Equal("notify", payload["node"]!.GetValue<string>());
        Assert.Equal("Drifted", payload["title"]!.GetValue<string>());
        Assert.Equal("2 contracts changed", payload["body"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_second_identical_post_adds_nothing()
    {
        _ = await _h.HoldLease();
        var port = Port();
        _ = await port.Post(_run, _node, item: null, "Drifted", "2 contracts changed", Token);

        var again = await port.Post(_run, _node, item: null, "Drifted", "2 contracts changed", Token);

        Assert.True(again.IsSuccess);
        _ = Assert.Single(_h.Store.Events);
    }

    [Fact]
    public async Task Every_item_of_a_loop_posts_its_own_note_once()
    {
        _ = await _h.HoldLease();
        var port = Port();

        _ = await port.Post(_run, _node, item: 1, "Drifted", body: null, Token);
        _ = await port.Post(_run, _node, item: 2, "Drifted", body: null, Token);
        _ = await port.Post(_run, _node, item: 2, "Drifted", body: null, Token);

        Assert.Equal([1, 2], _h.Store.Events.Select(static e => JsonNode.Parse(e.Envelope.Payload)!["item"]!.GetValue<int>()));
        Assert.NotEqual(NeedsYouRowIds.WorkflowNotify(_run, _node, 1), NeedsYouRowIds.WorkflowNotify(_run, _node, 2));
    }

    [Fact]
    public async Task A_post_without_the_lease_is_refused_and_appends_nothing()
    {
        var posted = await Port().Post(_run, _node, item: null, "Drifted", body: null, Token);

        Assert.True(posted.IsError);
        Assert.Empty(_h.Store.Events);
    }

    [Fact]
    public async Task A_note_the_owner_opted_in_is_recorded_as_quiet()
    {
        _ = await _h.HoldLease();
        _h.Profiles.Live = With(new DigestSettings(Enabled: true, Quiet: ["nightly/notify"]));

        _ = await Port().Post(_run, _node, item: null, "Nothing drifted", body: null, Token);

        Assert.True(Quiet());
    }

    [Fact]
    public async Task A_note_that_is_not_opted_in_keeps_the_payload_it_had()
    {
        _ = await _h.HoldLease();
        _h.Profiles.Live = With(new DigestSettings(Enabled: true, Quiet: ["nightly/say_done"]));

        _ = await Port().Post(_run, _node, item: null, "Drifted", body: null, Token);

        Assert.False(Quiet());
    }

    [Fact]
    public async Task The_quiet_list_does_nothing_while_the_digest_is_off()
    {
        _ = await _h.HoldLease();
        _h.Profiles.Live = With(new DigestSettings(Quiet: ["nightly/notify"]));

        _ = await Port().Post(_run, _node, item: null, "Nothing drifted", body: null, Token);

        Assert.False(Quiet());
    }

    [Fact]
    public async Task A_profile_that_cannot_be_read_shows_the_note()
    {
        _ = await _h.HoldLease();
        _h.Profiles.Live = Core.SindriErrors.ProfileUnreadable.With("permission denied");

        var posted = await Port().Post(_run, _node, item: null, "Nothing drifted", body: null, Token);

        Assert.True(posted.IsSuccess);
        Assert.False(Quiet());
    }

    private static LoadedProfile With(DigestSettings digest)
    {
        var loaded = SliceHarness.Profile();
        return loaded with { Profile = loaded.Profile with { Digest = digest } };
    }

    private bool Quiet() => JsonNode.Parse(Assert.Single(_h.Store.Events).Envelope.Payload)!["quiet"]?.GetValue<bool>() ?? false;
}
