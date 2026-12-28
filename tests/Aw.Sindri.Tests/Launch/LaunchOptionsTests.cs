using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items.Vocabulary;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The item's launch block (UI spec E-2, launcher L-15): decided from projections only.</summary>
[Lane(TestLane.Unit)]
public sealed class LaunchOptionsTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);
    private static readonly ItemId _item = ItemId.From("ITM-" + new string('1', 32));
    private static readonly SessionId _session = SessionId.From("0b1c2d3e-0000-4000-8000-000000000001");

    private static ItemRow Item(ItemState state = ItemState.Running) =>
        new(_item, "Ship it", RepoName.From("web"), state, Step: null, Version: 1, "human:cli", _now, _now, _now, Link: null, Alias: null, Body: null, WaitingOn: null, Instance: null, Owner: null, Sequence: 1);

    private static LaunchRow Row(int n, LaunchState state, bool live = false, SessionId? reported = null, string? code = null, TimeSpan? age = null) =>
        new(LaunchId.From("LCH-" + n.ToString("x32", System.Globalization.CultureInfo.InvariantCulture)), _item, RepoName.From("web"), LaunchMode.Open, AgentId.From("claude-code"), "click", state,
            _now - (age ?? TimeSpan.FromMinutes(5)), OutcomeAt: null, code, Message: null, Stage: null, SessionId: null, reported, TabTitle: "sindri " + _item.Value, Viewer: null, Late: false,
            Attach: state == LaunchState.Started ? ["tmux", "attach"] : null, CatalogSource: null, ArgvHash: null, live || state != LaunchState.Started ? null : new LaunchEnd(SessionEndReason.Exit, 0, _now), LaunchStep.None, Sequence: n);

    private static ItemLaunch For(ItemRow item, params LaunchRow[] launches) => LaunchOptions.For(new LaunchOptionInputs
    {
        Item = item,
        Launches = launches,
        InCatalog = static _ => true,
        Now = _now,
        RepoPath = "/work/web",
    });

    [Fact]
    public void Attach_offered_only_when_has_session()
    {
        var none = For(Item());
        var live = For(Item(), Row(1, LaunchState.Started, live: true));
        var ended = For(Item(), Row(1, LaunchState.Started, live: false));

        Assert.Equal([LaunchMode.Open], none.Modes);
        Assert.Equal([LaunchMode.Open, LaunchMode.Attach], live.Modes);
        Assert.NotNull(live.Attach);
        Assert.Equal([LaunchMode.Open], ended.Modes);
        Assert.Null(ended.Attach);
    }

    [Fact]
    public void Resume_needs_an_ended_session_with_a_session_id()
    {
        var ended = Row(1, LaunchState.Started, live: false, reported: _session);

        Assert.DoesNotContain(LaunchMode.Resume, For(Item(), Row(1, LaunchState.Started, live: false)).Modes);   // no session id
        Assert.Contains(LaunchMode.Resume, For(Item(), ended).Modes);
    }

    [Fact]
    public void Resumable_reads_session_reported_after_rebuild()
    {
        var launch = For(Item(), Row(1, LaunchState.Started, live: false, reported: _session));

        Assert.Equal(_session, launch.Resumable?.SessionId);
    }

    [Fact]
    public void Confirm_set_within_window_and_after_007_009()
    {
        var started = For(Item(), Row(1, LaunchState.Started, live: false, age: TimeSpan.FromMinutes(30)));
        var interrupted = For(Item(), Row(1, LaunchState.Failed, code: SindriErrors.LaunchInterrupted.Code));
        var timedOut = For(Item(), Row(1, LaunchState.Failed, code: SindriErrors.LaunchTimedOut.Code));
        var refused = For(Item(), Row(1, LaunchState.Failed, code: SindriErrors.LaunchAgentMissing.Code));
        var old = For(Item(), Row(1, LaunchState.Started, live: false, age: TimeSpan.FromHours(3)));

        Assert.NotNull(started.Confirm);
        Assert.NotNull(interrupted.Confirm);
        Assert.NotNull(timedOut.Confirm);
        Assert.Null(refused.Confirm);
        Assert.Null(old.Confirm);
    }

    private static LaunchRow Attached(int n, LaunchState state = LaunchState.Started, SessionId? session = null, TimeSpan? age = null) =>
        Row(n, state, live: true, age: age) with { Mode = LaunchMode.Attach, SessionId = session ?? _session };   // an attach records the live session's id and never ends

    [Fact]
    public void An_attach_row_is_never_offered_as_a_session_to_resume()
    {
        var open = Row(1, LaunchState.Started, live: true) with { SessionId = _session };

        var launch = For(Item(), Attached(2), open);

        Assert.Equal([LaunchMode.Open, LaunchMode.Attach], launch.Modes);   // attach to the running session; never a second agent on it
        Assert.Null(launch.Resumable);
    }

    [Fact]
    public void An_older_ended_session_is_not_resumable_while_a_newer_one_of_the_agent_runs()
    {
        var ended = Row(1, LaunchState.Started, live: false, reported: _session, age: TimeSpan.FromMinutes(40));
        var running = Row(2, LaunchState.Started, live: true);

        var launch = For(Item(), running, ended);

        Assert.DoesNotContain(LaunchMode.Resume, launch.Modes);
        Assert.Null(launch.Resumable);
    }

    [Fact]
    public void An_attach_row_is_not_a_start_for_the_confirm_or_the_last_started()
    {
        var attachOnly = For(Item(), Attached(1));
        var afterEndedOpen = For(Item(), Attached(2), Row(1, LaunchState.Started, live: false, age: TimeSpan.FromHours(3)));

        Assert.Null(attachOnly.Confirm);
        Assert.Null(attachOnly.LastStarted);
        Assert.Null(afterEndedOpen.Confirm);   // the open is past the window; the attach started nothing
        Assert.Equal(_now - TimeSpan.FromHours(3), afterEndedOpen.LastStarted?.At);
    }

    [Fact]
    public void A_closed_item_offers_nothing()
    {
        var closed = For(Item(ItemState.Done), Row(1, LaunchState.Started, live: true));

        Assert.Empty(closed.Modes);
        Assert.Empty(closed.Blockers);
    }

    [Fact]
    public void Default_target_is_the_profiles_then_the_first_of_the_order()
    {
        var builtIn = For(Item());
        var first = LaunchOptions.For(new LaunchOptionInputs { Item = Item(), Launches = [], InCatalog = static _ => true, Now = _now, First = AgentId.From("codex") });
        var profile = LaunchOptions.For(new LaunchOptionInputs { Item = Item(), Launches = [], InCatalog = static _ => true, Now = _now, First = AgentId.From("codex"), Settings = new LaunchSettings(Default: AgentId.From("antigravity")) });

        Assert.Equal(("claude-code", "builtIn"), (builtIn.DefaultTarget.Value, builtIn.ChosenBy));
        Assert.Equal(("codex", "builtIn"), (first.DefaultTarget.Value, first.ChosenBy));
        Assert.Equal(("antigravity", "profile"), (profile.DefaultTarget.Value, profile.ChosenBy));
    }

    [Fact]
    public void A_repo_without_a_path_blocks_an_open()
    {
        var launch = LaunchOptions.For(new LaunchOptionInputs { Item = Item(), Launches = [], InCatalog = static _ => true, Now = _now });

        Assert.Equal([SindriErrors.LaunchRepoMissing.Code], launch.Blockers.Select(static b => b.Code), StringComparer.Ordinal);
    }
}
