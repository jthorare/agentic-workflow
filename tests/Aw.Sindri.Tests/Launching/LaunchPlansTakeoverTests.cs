using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launching;

/// <summary>An open that takes over from a stopped agent of the card works in that agent's worktree, and only there (issue 5696).</summary>
[Lane(TestLane.Unit)]
public sealed class LaunchPlansTakeoverTests
{
    private const string Tree = "/work/demo/.claude/worktrees/sindri-open-old";

    private static readonly LaunchId _old = LaunchId.From("LCH-" + new string('0', 31) + "1");
    private static readonly LaunchId _new = LaunchId.From("LCH-" + new string('0', 31) + "2");
    private static readonly ItemId _otherItem = ItemId.From("ITM-" + new string('7', 32));
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private static readonly SessionId _session = SessionId.From("0198f2a1-0000-7000-8000-000000000001");

    private readonly LauncherRig _rig = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]   // an agent that never reported a conversation leaves its folder all the same
    public async Task It_takes_over_the_folder_and_never_the_conversation(bool hasSession)
    {
        await Stopped(hasSession: hasSession);

        var launched = await TakeOver(_card);

        Assert.True(launched, string.Join(' ', _rig.Failures.Select(static f => f.Message)));
        var request = Assert.Single(_rig.Launcher.Requests);
        Assert.Equal((LaunchMode.Open, "codex", Tree, "/work/demo", null), (request.Mode, request.Agent.Value, request.Worktree, request.RepoPath, request.Resume));
    }

    [Theory]
    [InlineData("card", "another card")]
    [InlineData("item", "another work item")]
    [InlineData("repo", "another repo")]
    [InlineData("step", "workflow step")]
    [InlineData("gone", "is gone")]
    [InlineData("checkout", "main checkout")]
    [InlineData("live", "still runs")]
    [InlineData("unknown", "knows no")]
    public async Task What_is_not_the_cards_own_stopped_agent_starts_nothing(string what, string says)
    {
        await Stopped(
            item: string.Equals(what, "item", StringComparison.Ordinal) ? _otherItem : A.FirstItemId,
            folder: what switch { "repo" => "/work/else/.claude/worktrees/sindri-open-old", "checkout" => "/work/demo", _ => Tree },
            step: string.Equals(what, "step", StringComparison.Ordinal),
            live: string.Equals(what, "live", StringComparison.Ordinal));
        if (string.Equals(what, "gone", StringComparison.Ordinal))
        {
            _ = _rig.Folders.Reaching(Tree, FolderReach.Gone);
        }

        var launched = await TakeOver(
            string.Equals(what, "card", StringComparison.Ordinal) ? BoardCardId.From("crd-2") : _card,
            string.Equals(what, "unknown", StringComparison.Ordinal) ? LaunchId.From("LCH-" + new string('9', 32)) : _old);

        Assert.False(launched);
        Assert.Empty(_rig.Launcher.Requests);
        Assert.Contains(says, Assert.Single(_rig.Failures).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_event_without_the_field_reads_and_writes_as_before()
    {
        const string line = """{"launchId":"LCH-00000000000000000000000000000001","item":"ITM-00000000000000000000000000000001","mode":"open","target":"codex","chosenBy":"click"}""";

        var read = AwJson.Deserialize<ItemOpenRequested>(Encoding.UTF8.GetBytes(line), SliceHarness.Json).Value;

        Assert.Null(read.TakesOverFrom);
        Assert.Equal(line, Encoding.UTF8.GetString(AwJson.Serialize(read, SliceHarness.Json)));
    }

    private async Task<bool> TakeOver(BoardCardId card, LaunchId? from = null)
    {
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(_new, A.FirstItemId, LaunchMode.Open, AgentId.From("codex"), "click") { Card = card, CardKnown = true, TakesOverFrom = from ?? _old };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _new.Value, A.FirstItemId);
        return await _rig.Launch(Assert.Single(await _rig.Tick(), static p => p.Request.Launch == _new));
    }

    // the card's agent that ran in its worktree
    private async Task Stopped(ItemId? item = null, string folder = Tree, bool step = false, bool live = false, bool hasSession = true)
    {
        await _rig.Boot();
        await _rig.Item();
        _ = await _rig.Tick();
        using var caller = _rig.Caller();
        var on = item ?? A.FirstItemId;
        var asked = new ItemOpenRequested(_old, on, LaunchMode.Open, AgentId.From("claude-code"), "default") { Card = _card, CardKnown = true };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _old.Value, on);
        var started = new LaunchStarted(
            _old, on, LaunchMode.Open, AgentId.From("claude-code"), hasSession ? _session : null, "sindri", new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null),
            ["tmux"], CatalogSource.Builtin, "sha256:a", Instance: null, State: step ? "build" : null)
        {
            Run = step ? "dev@3:1" : null,
            Node = step ? "build" : null,
            Folder = folder,
        };
        await _rig.Append(EventTypes.LaunchStarted, started, "launch.outcome:" + _old.Value, on);
        if (!live)
        {
            await _rig.Append(EventTypes.SessionEnded, new SessionEnded(_old, SessionEndReason.Exit, 0), "session.ended:" + _old.Value, on);
        }
    }
}
