using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;
using static Aw.Sindri.Ui.Tests.Projects.ProjectsFixture;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The Projects page (projects page spec §3, §3.1): the groups, the folds, the freshness line, the served sentence and when the page reads.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsPageTests
{
    private readonly ProjectsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_page_is_loading_until_its_first_answer()
    {
        var page = _f.Page();
        page.SetShown(shown: true);
        Assert.True(page.IsLoading);

        await page.Refresh(Url, Token);

        Assert.False(page.IsLoading);
    }

    [Fact]
    public async Task The_mixed_list_has_a_group_per_state_in_order_with_its_cards()
    {
        var page = await _f.Shown(Token);

        Assert.Equal(["In progress", "Planned", "Paused"], page.Groups.Select(g => g.Heading), StringComparer.Ordinal);
        Assert.Equal(["Checkout rewrite", "Kitchen", "Mobile app"], page.Groups.Select(g => Assert.Single(g.Cards).Name), StringComparer.Ordinal);
        Assert.All(page.Groups, g => Assert.Equal(1, g.Count));
        Assert.Equal("by hand", page.Groups[1].Cards[0].OriginChip);
        var mobile = page.Groups[2].Cards[0];
        Assert.Equal(("attached", "Waiting on the vendor"), (mobile.OriginChip, mobile.NotesFace));
        Assert.Null(page.Groups[0].Cards[0].OriginChip);
    }

    [Fact]
    public async Task A_state_the_page_does_not_know_gets_a_last_group_headed_by_its_word()
    {
        var list = Golden("mixed");
        list["projects"]![0]!["state"] = "someday";
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.Equal(["Planned", "Paused", "Someday"], page.Groups.Select(g => g.Heading), StringComparer.Ordinal);
        Assert.Equal("Checkout rewrite", Assert.Single(page.Groups[2].Cards).Name);
    }

    [Fact]
    public async Task Rows_with_the_same_last_activity_go_by_name()
    {
        var list = Golden("mixed");
        var second = list["projects"]![0]!.DeepClone();
        second["id"] = "linear:project/00000000-0000-4000-8000-0000000000aa";
        second["name"] = "Zebra";
        list["projects"]!.AsArray().Insert(1, second);
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.Equal(["Checkout rewrite", "Zebra"], page.Groups[0].Cards.Select(c => c.Name), StringComparer.Ordinal);
        Assert.Equal(2, page.Groups[0].Count);
    }

    [Fact]
    public async Task The_folds_count_their_cards_and_start_closed()
    {
        var page = await _f.Shown(Token);

        Assert.Equal(("Finished", 1, "Done or canceled in the last 14 days", false, true), (page.Finished.Title, page.Finished.Count, page.Finished.Why, page.Finished.IsOpen, page.Finished.IsVisible));
        Assert.Equal(("Hidden", 1, string.Empty, false, true), (page.Hidden.Title, page.Hidden.Count, page.Hidden.Why, page.Hidden.IsOpen, page.Hidden.IsVisible));
        Assert.Equal("Done Dec 29", page.Finished.Cards[0].Footer[0]);
        Assert.Equal("Billing cleanup", page.Hidden.Cards[0].Name);
    }

    [Fact]
    public async Task A_fold_with_no_cards_is_not_visible()
    {
        _f.Serve("syncing");

        var page = await _f.Shown(Token);

        Assert.Equal((0, false, 0, false), (page.Finished.Count, page.Finished.IsVisible, page.Hidden.Count, page.Hidden.IsVisible));
    }

    [Fact]
    public async Task A_fold_stays_open_across_a_refresh()
    {
        var page = await _f.Shown(Token);
        page.Finished.Toggle();
        Assert.True(page.Finished.IsOpen);

        await page.Refresh(Url, Token);

        Assert.True(page.Finished.IsOpen);
        Assert.Equal(1, page.Finished.Count);
        page.Finished.Toggle();
        Assert.False(page.Finished.IsOpen);
    }

    [Fact]
    public async Task The_freshness_line_joins_the_sources_and_the_viewer()
    {
        var page = await _f.Shown(Token);

        Assert.Equal("Linear synced 14 min ago · GitHub synced 14 min ago · Linear says you're Jo Smith", page.Freshness);
        Assert.False(page.FreshnessFailing);
    }

    [Fact]
    public async Task An_unset_github_login_keeps_the_hint_on_the_freshness_line_without_tinting_it()
    {
        var list = Golden("mixed");
        list["freshness"] = new JsonArray(new JsonObject
        {
            ["source"] = "github-login",
            ["state"] = "ok",
            ["text"] = "not known: connect GitHub or set review.login to see what is blocked on you",
            ["at"] = null,   // served as null: the row has no sync time
        });
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.False(page.FreshnessFailing);
        Assert.Contains("not known: connect GitHub or set review.login to see what is blocked on you", page.Freshness, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failing_source_tints_the_freshness_line()
    {
        _f.Serve("linear-failing");

        var page = await _f.Shown(Token);

        Assert.True(page.FreshnessFailing);
        Assert.Contains("Linear sync failed", page.Freshness, StringComparison.Ordinal);
        Assert.DoesNotContain("SND-INDEX-401", page.Freshness, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failing_sindri_row_says_what_could_not_be_read_without_the_raw_error()
    {
        var list = Golden("mixed");
        list["freshness"]!.AsArray().Add(new JsonObject { ["source"] = "sindri", ["state"] = "failing", ["text"] = "SND-REVIEWS-012: reviews.db is locked", ["at"] = null });
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.False(page.FreshnessFailing);   // the freshness line leaves Sindri's row out: the line above the rows says it, once (frames round 13, truth-failed)
        Assert.Contains("GitHub synced 14 min ago · Linear says you're Jo Smith", page.Freshness, StringComparison.Ordinal);
        Assert.DoesNotContain("couldn't be read", page.Freshness, StringComparison.Ordinal);
        Assert.Equal((true, "PRs, checks and agents couldn't be read just now"), (page.ShowsFactsMissing, page.FactsMissingText));   // grouped by state already: no tail
        Assert.DoesNotContain("SND-", page.Freshness, StringComparison.Ordinal);
        Assert.DoesNotContain("sindri", page.Freshness, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_source_this_build_does_not_know_keeps_its_served_name()
    {
        var list = Golden("syncing");
        list["freshness"]![0]!["source"] = "calendar";
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.Equal("calendar still syncing · Linear says you're Jo Smith", page.Freshness);
    }

    [Fact]
    public async Task Context_down_shows_names_only_with_the_served_sentence_as_a_banner()
    {
        _f.Serve("context-down");

        var page = await _f.Shown(Token);

        Assert.Equal(("Linear and GitHub data unavailable: Context is not answering", true, true, false), (page.Sentence, page.NamesOnly, page.IsBanner, page.IsEmptyBlock));
        Assert.Equal("Context is not answering", page.Freshness);
        Assert.All(page.Groups.SelectMany(g => g.Cards), c => Assert.True(c.NamesOnly));
    }

    [Fact]
    public async Task Linear_still_syncing_is_the_empty_block_without_Add_project()
    {
        _f.Serve("syncing");

        var page = await _f.Shown(Token);

        Assert.Equal(("Linear is still syncing. Projects you lead show up when it's done.", true, false, false), (page.Sentence, page.IsEmptyBlock, page.IsBanner, page.NamesOnly));
        Assert.Empty(page.Groups);
    }

    [Fact]
    public async Task Leading_nothing_is_the_empty_block_with_Add_project()
    {
        _f.Serve("empty-leads-nothing");

        var page = await _f.Shown(Token);

        Assert.Equal((true, false), (page.IsEmptyBlock, page.IsBanner));
        Assert.StartsWith("You don't lead any Linear projects", page.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Linear_not_connected_is_the_empty_block_with_Add_project()
    {
        _f.Serve("empty-no-linear");

        var page = await _f.Shown(Token);

        Assert.True(page.IsEmptyBlock);
    }

    private const string ServedMissingKey = "Linear needs a token. Run sindri index connect linear in your terminal to connect it.";

    private async Task<ProjectsPageViewModel> ShownWithMissingKey(Action<JsonNode>? edit = null)
    {
        var list = Golden("mixed");
        list["empty"] = ServedMissingKey;
        list["emptyCode"] = "linear-key-missing";
        edit?.Invoke(list);
        _f.Serve(list);
        return await _f.Shown(Token);
    }

    [Fact]
    public async Task A_missing_key_banner_says_what_is_wrong_in_plain_words_with_the_last_read_and_offers_Connect_Linear()
    {
        var page = await ShownWithMissingKey();

        Assert.Equal(("Sindri has no Linear key, so projects aren't refreshing. Last read 14m ago.", true, false, true), (page.Sentence, page.IsBanner, page.IsEmptyBlock, page.ShowsConnect));
        Assert.Equal("Connect Linear", page.ConnectText);
    }

    [Fact]
    public async Task The_last_read_counts_only_Linears_rows_never_a_newer_GitHub_row()
    {
        var page = await ShownWithMissingKey(list =>
        {
            foreach (var row in list["freshness"]!.AsArray().Where(r => string.Equals((string?)r!["source"], "github", StringComparison.Ordinal)))
            {
                row!["at"] = "2025-12-31T23:59:00.0000000Z";   // a minute ago: newer than every Linear row
            }
        });

        Assert.Equal("Sindri has no Linear key, so projects aren't refreshing. Last read 14m ago.", page.Sentence);
    }

    [Fact]
    public async Task A_missing_key_banner_with_no_last_read_leaves_the_last_read_out()
    {
        var page = await ShownWithMissingKey(list => list["freshness"] = new JsonArray());

        Assert.Equal("Sindri has no Linear key, so projects aren't refreshing.", page.Sentence);
    }

    [Fact]
    public async Task Without_a_key_the_identity_reads_as_last_seen_not_as_a_live_answer()
    {
        var page = await ShownWithMissingKey();

        Assert.EndsWith(" · last seen as Jo Smith", page.Freshness, StringComparison.Ordinal);
        Assert.DoesNotContain("Linear says", page.Freshness, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_banner_that_is_not_about_the_key_offers_no_Connect_Linear()
    {
        _f.Serve("context-down");

        var page = await _f.Shown(Token);

        Assert.False(page.ShowsConnect);
    }

    [Fact]
    public async Task Linear_not_connected_offers_Connect_Linear_in_the_empty_block()
    {
        _f.Serve("empty-no-linear");

        var page = await _f.Shown(Token);

        Assert.True(page.ShowsConnect);
    }

    [Theory]
    [InlineData("syncing")]
    [InlineData("empty-leads-nothing")]
    public async Task Connect_Linear_is_not_offered_while_Linear_is_syncing_or_connected(string scenario)
    {
        _f.Serve(scenario);

        var page = await _f.Shown(Token);

        Assert.False(page.ShowsConnect);
    }

    [Fact]
    public void Connect_Linear_asks_the_shell_once()
    {
        var page = _f.Page();
        var asked = 0;
        page.ConnectRequested += (_, _) => asked++;

        page.RequestConnect();

        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task A_list_with_no_sentence_is_neither_the_block_nor_the_banner()
    {
        var page = await _f.Shown(Token);

        Assert.Equal((null, false, false, false), (page.Sentence, page.IsEmptyBlock, page.IsBanner, page.NamesOnly));
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(807, false, false)]
    [InlineData(808, false, true)]
    [InlineData(867, false, true)]
    [InlineData(868, true, true)]
    [InlineData(2000, true, true)]
    public void The_columns_drop_as_the_page_narrows(double width, bool agents, bool wide)
    {
        var page = _f.Page();

        page.SetPageWidth(width);

        Assert.Equal((agents, wide), (page.ShowsAgents, page.ShowsWide));
    }

    [Fact]
    public async Task A_page_that_is_not_shown_does_not_read()
    {
        var page = _f.Page();

        await page.Refresh(Url, Token);

        Assert.Equal(0, _f.Server.ProjectsCalls);
        Assert.True(page.IsLoading);
    }

    [Fact]
    public async Task Becoming_the_page_shown_reads_at_once_without_the_hidden_projects()
    {
        var page = _f.Page();
        await page.Refresh(Url, Token);

        page.SetShown(shown: true);
        await page.CatchUp;

        Assert.Equal((1, false), (_f.Server.ProjectsCalls, _f.Server.LastProjectsAll));
        Assert.False(page.IsLoading);
    }

    [Fact]
    public async Task A_failed_read_keeps_the_last_answer_and_says_so()
    {
        var page = await _f.Shown(Token);
        _f.Server.ProjectsAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "The views have not caught up");

        await page.Refresh(Url, Token);

        Assert.NotEmpty(page.Error);
        Assert.Equal(3, page.Groups.Count);
        Assert.False(page.IsLoading);
        _f.Serve("mixed");
        await page.Refresh(Url, Token);
        Assert.Empty(page.Error);
    }
}
