using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using static Aw.Sindri.Ui.Tests.Projects.ProjectsFixture;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>Projects freshness UI and notes counter (#2805): failing sources keep codes in a tooltip, offer Connect or Retry, keep the viewer unwarned, and hide the notes counter on short drafts.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsFreshnessUiTests
{
    private readonly ProjectsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Failing_sources_keep_the_viewer_out_of_problems_and_put_codes_in_detail()
    {
        var list = Golden("mixed");
        list["freshness"] = new JsonArray(
            new JsonObject { ["source"] = "linear", ["state"] = "failing", ["text"] = "isn't connected", ["at"] = null, ["code"] = "SND-CONTEXT-002", ["reconnect"] = true },
            new JsonObject { ["source"] = "github", ["state"] = "ok", ["text"] = "synced 4 min ago", ["at"] = "2025-12-31T23:56:00.0000000Z" });
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.True(page.FreshnessFailing);
        Assert.Equal("Linear isn't connected", page.FreshnessProblems);
        Assert.Equal("GitHub synced 4 min ago · Linear says you're Jo Smith", page.FreshnessOk);
        Assert.Equal("Linear: SND-CONTEXT-002", page.FreshnessDetail);
        Assert.Equal(("Connect Linear", true, false), (page.FreshnessReconnectText, page.FreshnessNeedsReconnect, page.FreshnessCanRetry));
    }

    [Theory]
    [InlineData("github", "AW-CONNECTORS-002", "Connect GitHub")]
    [InlineData("linear", "SND-CONTEXT-002", "Connect Linear")]
    public async Task Single_reconnect_source_names_its_provider_button(string source, string code, string button)
    {
        var list = Golden("mixed");
        list["freshness"] = new JsonArray(
            new JsonObject { ["source"] = source, ["state"] = "failing", ["text"] = "needs sign-in", ["at"] = null, ["code"] = code, ["reconnect"] = true });
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.Equal((button, true, false), (page.FreshnessReconnectText, page.FreshnessNeedsReconnect, page.FreshnessCanRetry));
    }

    [Fact]
    public async Task Multiple_reconnect_sources_offer_Open_Connections()
    {
        var list = Golden("mixed");
        list["freshness"] = new JsonArray(
            new JsonObject { ["source"] = "linear", ["state"] = "failing", ["text"] = "isn't connected", ["at"] = null, ["code"] = "SND-CONTEXT-002", ["reconnect"] = true },
            new JsonObject { ["source"] = "github", ["state"] = "failing", ["text"] = "needs sign-in", ["at"] = null, ["code"] = "AW-CONNECTORS-002", ["reconnect"] = true });
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.Equal("Linear isn't connected · GitHub needs sign-in", page.FreshnessProblems);
        Assert.Equal("Linear: SND-CONTEXT-002 · GitHub: AW-CONNECTORS-002", page.FreshnessDetail);
        Assert.Equal("Linear says you're Jo Smith", page.FreshnessOk);
        Assert.Equal(("Open Connections", true, false), (page.FreshnessReconnectText, page.FreshnessNeedsReconnect, page.FreshnessCanRetry));
    }

    [Fact]
    public async Task A_non_reconnect_failing_source_offers_Retry_instead_of_Connect()
    {
        _f.Serve("linear-failing");

        var page = await _f.Shown(Token);

        Assert.True(page.FreshnessFailing);
        Assert.Equal("Linear sync failed", page.FreshnessProblems);
        Assert.Equal("Linear says you're Jo Smith", page.FreshnessOk);
        Assert.Equal("Linear: SND-INDEX-401", page.FreshnessDetail);
        Assert.Null(page.FreshnessReconnectText);
        Assert.Equal((false, true), (page.FreshnessNeedsReconnect, page.FreshnessCanRetry));
    }

    [Fact]
    public async Task Served_text_in_a_failing_row_is_drawn_plain()
    {
        var list = Golden("mixed");
        list["freshness"] = new JsonArray(
            new JsonObject { ["source"] = "linear", ["state"] = "failing", ["text"] = "sync\u202E failed", ["at"] = null, ["code"] = "SND-INDEX\u001B[31m-401" },
            new JsonObject { ["source"] = "github", ["state"] = "ok", ["text"] = "synced\u0007 just now", ["at"] = null });
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.Equal(("Linear sync failed", "Linear: SND-INDEX-401"), (page.FreshnessProblems, page.FreshnessDetail));
        Assert.Equal("GitHub synced just now · Linear says you're Jo Smith", page.FreshnessOk);
    }

    [Fact]
    public async Task Notes_counter_stays_hidden_until_the_draft_gets_near_the_limit()
    {
        var card = (await _f.Shown(Token)).Groups[0].Cards[0];
        card.BeginEdit();

        card.Draft = "short note";
        Assert.False(card.ShowsCounter);

        card.Draft = new string('a', 12_000);
        Assert.True(card.ShowsCounter);
    }
}
