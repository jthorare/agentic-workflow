using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>The Agents page's groups and Needs you ranking (#3082): Needs you (asking &gt; limited &gt; recycle), Started by Sindri, Working, Idle, and folded Other for unknown-place sessions.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsPageGroupingTests
{
    private const string Claude = "claude-code/";
    private const string Codex = "codex/";

    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Clone(JsonNode list, string from, string suffix, string title, string state)
    {
        var copy = AgentsPageFixture.Row(list, from).DeepClone().AsObject();
        copy["ref"] = from + "dddddddd-0000-4000-8000-" + suffix;
        copy["id"] = "dddddddd-0000-4000-8000-" + suffix;
        copy["title"] = title;
        copy["state"] = state;
        if (!string.Equals(state, "asking", StringComparison.Ordinal))
        {
            copy["asking"] = null;
        }

        list["sessions"]!.AsArray().Add(copy);
        return copy;
    }

    [Fact]
    public async Task Agents_groups_into_Needs_you_Started_by_Sindri_Working_Idle_and_folded_Other_3082()
    {
        var list = AgentsPageFixture.Edited(_ => { });
        _ = Clone(list, Claude, "000000000011", "idle-lane", "idle");
        var unknown = Clone(list, Claude, "000000000012", "judge-cli-one-shot", "idle");
        unknown["lane"] = null;
        unknown["host"] = new JsonObject { ["kind"] = "unknown", ["label"] = "unknown", ["socketKind"] = null, ["attachedClients"] = null, ["terminal"] = null, ["session"] = null, ["pane"] = null, ["socket"] = null, ["rexBlock"] = null };
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.Equal([Labels.NeedsYouGroup, Labels.StartedBySindri, Labels.WorkingGroup, Labels.IdleGroup, Labels.OtherGroup], page.Groups.Select(g => g.Name), StringComparer.Ordinal);
        Assert.True(page.Groups[0].IsExpanded);
        Assert.True(page.Groups[1].IsExpanded);
        Assert.True(page.Groups[2].IsExpanded);
        Assert.True(page.Groups[3].IsExpanded);
        Assert.False(page.Groups[4].IsExpanded);
        Assert.Equal(["judge-cli-one-shot"], page.Groups[4].Rows.Select(r => r.TitleText), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Needs_you_ranks_asking_above_limited_above_recycle_and_shows_each_reason_3082()
    {
        var list = AgentsPageFixture.Edited(l => AgentsPageFixture.Row(l, Codex)["title"] = "zz-ask");
        var recycle = Clone(list, Claude, "000000000021", "aa-recycle", "running");
        recycle["needsYou"] = new JsonObject { ["kind"] = "recycle", ["rank"] = 2, ["reason"] = "at 210k, recycle from a digest" };
        var limited = Clone(list, Claude, "000000000022", "mm-limit", "idle");
        limited["needsYou"] = new JsonObject { ["kind"] = "limited", ["rank"] = 1, ["reason"] = "stopped at its weekly limit, resets Dec 23 17:00 UTC" };
        _f.Serve(list);

        var page = await _f.Shown(Token);

        var needs = page.Groups[0];
        Assert.Equal((Labels.NeedsYouGroup, "Needs you (3)"), (needs.Name, needs.Header));
        Assert.Equal(["zz-ask", "mm-limit", "aa-recycle"], needs.Rows.Select(r => r.TitleText), StringComparer.Ordinal);
        Assert.Equal("stopped at its weekly limit, resets Dec 23 17:00 UTC", needs.Rows[1].AskingText);
        Assert.Equal("at 210k, recycle from a digest", needs.Rows[2].AskingText);
        Assert.All(needs.Rows, r => Assert.True(r.HasAsking));
        Assert.DoesNotContain(page.Groups.Skip(1).SelectMany(g => g.Rows), r => string.Equals(r.TitleText, "aa-recycle", StringComparison.Ordinal) || string.Equals(r.TitleText, "mm-limit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Head_counts_non_asking_needs_you_rows_instead_of_saying_0_asking_you_3082()
    {
        var list = AgentsPageFixture.Edited(l =>
        {
            AgentsPageFixture.Remove(l, Codex);
            AgentsPageFixture.Remove(l, "cursor/");
            AgentsPageFixture.Row(l, Claude)["needsYou"] = new JsonObject { ["kind"] = "recycle", ["rank"] = 2, ["reason"] = "at 205k, recycle from a digest" };
            var second = Clone(l, Claude, "000000000031", "ideas", "running");
            second["needsYou"] = new JsonObject { ["kind"] = "recycle", ["rank"] = 2, ["reason"] = "at 210k, recycle from a digest" };
            l["counts"] = new JsonObject { ["live"] = 2, ["asking"] = 0, ["outsideWorkflow"] = 2 };
        });
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.True(page.HasAsking);
        Assert.Equal("2 agents · 2 need you", page.Head);
        Assert.True(page.FocusNeedsYou());
        Assert.Equal(page.Groups[0].Rows[0].Ref, page.SelectedKey);
    }

    [Fact]
    public async Task Expanding_Other_stays_expanded_across_refreshes_3082()
    {
        var list = AgentsPageFixture.Edited(_ => { });
        var unknown = Clone(list, Claude, "000000000041", "one-shot", "idle");
        unknown["lane"] = null;
        unknown["host"] = new JsonObject { ["kind"] = "unknown", ["label"] = "unknown", ["socketKind"] = null, ["attachedClients"] = null, ["terminal"] = null, ["session"] = null, ["pane"] = null, ["socket"] = null, ["rexBlock"] = null };
        _f.Serve(list);
        var page = await _f.Shown(Token);
        var other = page.Groups.Single(g => string.Equals(g.Name, Labels.OtherGroup, StringComparison.Ordinal));
        Assert.False(other.IsExpanded);

        other.Toggle();
        await page.Refresh(AgentsPageFixture.Url, Token);

        Assert.True(other.IsExpanded);
    }

    [Fact]
    public async Task A_search_opens_the_folded_Other_group_and_clearing_it_folds_it_again_3082()
    {
        var list = AgentsPageFixture.Edited(_ => { });
        var unknown = Clone(list, Claude, "000000000051", "one-shot", "idle");
        unknown["lane"] = null;
        unknown["host"] = new JsonObject { ["kind"] = "unknown", ["label"] = "unknown", ["socketKind"] = null, ["attachedClients"] = null, ["terminal"] = null, ["session"] = null, ["pane"] = null, ["socket"] = null, ["rexBlock"] = null };
        _f.Serve(list);
        var page = await _f.Shown(Token);

        page.SearchText = "one-shot";
        Assert.True(page.Groups.Single().IsExpanded);

        page.SearchText = string.Empty;
        Assert.False(page.Groups.Single(g => string.Equals(g.Name, Labels.OtherGroup, StringComparison.Ordinal)).IsExpanded);
    }
}
