using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Home;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Home;
using Aw.Sindri.Ui.ViewModels.Rows;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>Home's filters, decision rows and source line (issue 5250): what each filter offers and hides, the three empty lists that must not read alike, and an older Sindri's answer.</summary>
[Lane(TestLane.Unit)]
public sealed class HomeRowsFilterTests
{
    private static HomeRowsViewModel Shown(HomeView page)
    {
        var home = new HomeRowsViewModel();
        home.Show([page], HomePages.Now);
        return home;
    }

    // Two repos, one project, all three urgencies.
    private static HomeView Mixed() => HomePages.Of(
        HomePages.Decision("need:a", repo: "api", project: "Billing"),
        HomePages.Row("gh:b", repo: "web", blocks: 2),
        HomePages.Row("gh:c", repo: "web"),
        HomePages.Decision("need:d", urgency: "later"));

    private static HomeRowFilter Filter(HomeRowsViewModel home, string noun) => home.Filters.Single(f => f.Name.EndsWith("filter by " + noun, StringComparison.Ordinal));

    private static string[] Words(HomeRowFilter filter) => [.. filter.Choices.Select(c => c.Text)];

    private static string[] Keys(HomeRowsViewModel home) => [.. home.Groups.SelectMany(g => g.Rows).Select(r => r.Key)];

    private static HomeSourceHealthView Down(string name, DateTimeOffset? read, string? reason = null) => new(name, "unavailable", read, reason);

    [Fact]
    public void Each_filter_offers_only_values_the_rows_have()
    {
        var home = Shown(Mixed());

        Assert.Equal(["All repos", "api", "web"], Words(Filter(home, "repo")), StringComparer.Ordinal);
        Assert.Equal(["All projects", "Billing"], Words(Filter(home, "project")), StringComparer.Ordinal);
        Assert.Equal(["Any urgency", "Blocking", "Waiting", "Can wait"], Words(Filter(home, "urgency")), StringComparer.Ordinal);
        Assert.True(home.HasFilters);
    }

    [Fact]
    public void A_filter_every_row_would_pass_is_not_offered()
    {
        var home = Shown(HomePages.Of(HomePages.Row("gh:a", repo: "web"), HomePages.Row("gh:b", repo: "web")));

        Assert.All(home.Filters, f => Assert.False(f.IsOffered));
        Assert.False(home.HasFilters);
    }

    [Fact]
    public void A_picked_repo_hides_the_other_rows_and_says_how_many_show()
    {
        var home = Shown(Mixed());

        Filter(home, "repo").Pick("web");

        Assert.Equal(["gh:b", "gh:c"], Keys(home), StringComparer.Ordinal);
        Assert.Equal((true, "2 of 4 shown", null), (home.IsFiltered, home.ShownLine, home.EmptyLine));
        Assert.Equal(4, home.Tabs[0].Count);   // the tabs, and the top bar that reads them, keep the whole count
    }

    [Theory]
    [InlineData("blocking", "need:a gh:b")]
    [InlineData("waiting", "gh:c")]
    [InlineData("later", "need:d")]
    public void Urgency_reads_a_decisions_own_word_and_else_whether_something_waits_behind_the_row(string urgency, string keys)
    {
        var home = Shown(Mixed());

        Filter(home, "urgency").Pick(urgency);

        Assert.Equal(keys.Split(' '), Keys(home), StringComparer.Ordinal);
    }

    [Fact]
    public void Two_filters_both_hold_and_one_call_clears_them()
    {
        var home = Shown(Mixed());
        Filter(home, "repo").Pick("web");
        Filter(home, "urgency").Pick("blocking");
        Assert.Equal(["gh:b"], Keys(home), StringComparer.Ordinal);

        Assert.True(home.ClearFilters());

        Assert.Equal(4, Keys(home).Length);
        Assert.Equal((false, null), (home.IsFiltered, home.ShownLine));
        Assert.False(home.ClearFilters());   // nothing left to clear: Esc goes on to the next layer
    }

    [Fact]
    public void A_filter_with_no_match_does_not_read_like_an_empty_queue()
    {
        var home = Shown(Mixed());
        Filter(home, "repo").Pick("api");
        Filter(home, "urgency").Pick("later");

        Assert.Equal(("No match: the filters hide 4 rows", "0 of 4 shown"), (home.EmptyLine, home.ShownLine));
        Assert.Equal(("Nothing needs you.", null), (Shown(HomePages.Of()).EmptyLine, Shown(HomePages.Of()).ShownLine));
    }

    [Fact]
    public void A_tab_with_no_rows_says_so_even_while_a_filter_is_on()
    {
        var home = Shown(Mixed());
        Filter(home, "repo").Pick("web");

        home.Select(HomeSplit.Agents);

        Assert.Equal(("Nothing in Agents", null), (home.EmptyLine, home.ShownLine));
    }

    [Fact]
    public void A_refresh_keeps_the_filter_when_its_last_row_left()
    {
        var home = Shown(Mixed());
        Filter(home, "repo").Pick("api");

        home.Show([HomePages.Of(HomePages.Row("gh:b", repo: "web"))], HomePages.Now);

        Assert.Equal(("No match: the filters hide 1 row", true), (home.EmptyLine, home.IsFiltered));
        Assert.Equal(["All repos", "api", "web"], Words(Filter(home, "repo")), StringComparer.Ordinal);
        _ = home.ClearFilters();
        Assert.Equal(["All repos", "web"], Words(Filter(home, "repo")), StringComparer.Ordinal);
    }

    [Fact]
    public void An_empty_list_with_a_failed_source_never_says_that_nothing_needs_you()
    {
        var home = Shown(HomePages.Of() with { Sources = [HomePages.Read("home-runs"), Down("workflow-questions", HomePages.Now.AddMinutes(-18))] });

        Assert.Equal("Nothing waiting in what Sindri could read", home.EmptyLine);
        Assert.Equal("Not up to date: workflow questions (last read 08:52)", home.SourceLine);
        home.Select(HomeSplit.Work);
        Assert.Equal("Nothing waiting in what Sindri could read", home.EmptyLine);
    }

    [Fact]
    public void The_source_line_names_each_source_in_words_and_never_by_its_raw_name()
    {
        var sources = new[] { Down("aw-meta-owner", read: null), Down("brand-new-source", HomePages.Now.AddDays(-1)), new HomeSourceHealthView("home-lanes", "stale", HomePages.Now.AddMinutes(-10)) };

        var home = Shown(HomePages.Of(HomePages.Row("gh:a")) with { Sources = sources });

        Assert.Equal("Not up to date: questions from agent lanes (not read yet), another source (last read 16 Dec 09:10), agent lanes (last read 09:00)", home.SourceLine);
        Assert.Null(home.EmptyLine);
    }

    [Fact]
    public void A_source_says_why_it_could_not_be_read_and_keeps_the_time_of_its_last_good_read()
    {
        const string Why = "your GitHub login is not set (review.login in the profile)";

        var never = Shown(HomePages.Of() with { Sources = [Down("reviews", read: null, Why)] });
        var before = Shown(HomePages.Of() with { Sources = [Down("reviews", HomePages.Now.AddMinutes(-18), Why)] });

        Assert.Equal("Not up to date: reviews: " + Why, never.SourceLine);
        Assert.Equal("Not up to date: reviews (last read 08:52): " + Why, before.SourceLine);
    }

    [Fact]
    public void Each_reason_has_its_own_line_and_sources_with_the_same_one_share_it()
    {
        var sources = new[]
        {
            Down("aw-meta-owner", read: null, "aw-meta failed: exit 2, no answer"),
            Down("boards", read: null),
            Down("home-lanes", HomePages.Now.AddMinutes(-18), "aw-meta failed:\n  exit 2, no answer"),   // a reason's own line break never looks like the next source
            Down("skill-sessions", read: null, "the launches view could not be read; try again"),
        };

        var home = Shown(HomePages.Of() with { Sources = sources });

        Assert.Equal(
            "Not up to date:\nquestions from agent lanes, agent lanes (last read 08:52): aw-meta failed: exit 2, no answer\nboards (not read yet)\nwaiting skills: the launches view could not be read; try again",
            home.SourceLine);
    }

    [Fact]
    public void A_stale_source_and_a_blank_reason_show_only_the_time()
    {
        var sources = new[] { new HomeSourceHealthView("home-runs", "stale", HomePages.Now.AddMinutes(-10), "not read in the last 5 minutes"), Down("reviews", read: null, " ") };

        var home = Shown(HomePages.Of() with { Sources = sources });

        Assert.Equal("Not up to date: failed runs (last read 09:00), reviews (not read yet)", home.SourceLine);
    }

    [Theory]
    [InlineData("agent-asking", "Agents", nameof(RowGlyph.NeedsYou))]
    [InlineData("review-requested", "Reviews", nameof(RowGlyph.InReview))]
    [InlineData("review-new-commits", "Reviews", nameof(RowGlyph.InReview))]
    public void A_waiting_skill_or_review_is_on_its_own_tab_with_its_glyph(string kind, string tab, string glyph)
    {
        var home = Shown(HomePages.Of(HomePages.Row("gh:a", kind)));

        Assert.Equal(["All", tab], home.Tabs.Where(t => t.Count == 1).Select(t => t.Label), StringComparer.Ordinal);
        home.Select(home.Tabs.Single(t => string.Equals(t.Label, tab, StringComparison.Ordinal)).Split);
        var row = Assert.Single(home.Groups[0].Rows);
        Assert.Equal(glyph, Enum.GetName(RowGlyphs.For(row.Kind, row.StateClass, row.StateKey)));
    }

    [Fact]
    public void A_waiting_skill_names_its_run_and_never_calls_it_a_session()
    {
        var row = Shown(HomePages.Of(HomePages.Decision("need:a") with { Kind = "agent-asking" })).Groups[0].Rows[0];

        Assert.Equal(new RowFact(RowFactKind.Ref, "nightly@3:12"), row.Facts[HomeRowItem.Object]);
    }

    [Fact]
    public void A_source_that_is_not_set_up_is_not_behind_and_an_empty_list_says_nothing_needs_you()
    {
        var home = Shown(HomePages.Of() with { Sources = [HomePages.Read("home-runs"), new("aw-meta-owner", "not-set-up", LastGoodRead: null, "no aw-meta"), new("home-lanes", "not-set-up", HomePages.Now.AddDays(-2))] });

        Assert.Equal(("Nothing needs you.", null), (home.EmptyLine, home.SourceLine));
    }

    [Fact]
    public void A_source_state_this_app_does_not_know_counts_as_behind()
    {
        var home = Shown(HomePages.Of() with { Sources = [new("home-runs", "paused", HomePages.Now.AddMinutes(-10)), new("home-lanes", "not-set-up", LastGoodRead: null)] });

        Assert.Equal(("Nothing waiting in what Sindri could read", "Not up to date: failed runs (last read 09:00)"), (home.EmptyLine, home.SourceLine));
    }

    [Fact]
    public void The_served_urgency_wins_over_the_apps_own_rule()
    {
        var home = Shown(HomePages.Of(
            HomePages.Row("gh:a", blocks: 2) with { Urgency = "later" },
            HomePages.Decision("need:b", urgency: "blocking") with { Urgency = "waiting" },
            HomePages.Row("gh:c", blocks: 1)));   // an older Sindri sends none: something waits behind it, so it is blocking

        Filter(home, "urgency").Pick("later");
        Assert.Equal(["gh:a"], Keys(home), StringComparer.Ordinal);
        Filter(home, "urgency").Pick("waiting");
        Assert.Equal(["need:b"], Keys(home), StringComparer.Ordinal);
        Filter(home, "urgency").Pick("blocking");
        Assert.Equal(["gh:c"], Keys(home), StringComparer.Ordinal);
    }

    [Fact]
    public void A_decision_row_says_what_is_next_its_project_its_repo_and_how_many_places_ask()
    {
        var row = Shown(HomePages.Of(HomePages.Decision("need:a", repo: "api", project: "Billing", places: 3))).Groups[0].Rows[0];

        Assert.Equal(("Title of need:a", "Answer the question · Billing", "20m"), (row.Title, row.SubLine, row.Age));
        Assert.Equal(new RowFact(RowFactKind.Text, "3 places ask"), row.Facts[HomeRowItem.Why]);
        Assert.Equal(new RowFact(RowFactKind.Ref, "repo api"), row.Facts[HomeRowItem.Object]);
        Assert.Equal(new RowFact(RowFactKind.Person, "workflow nightly"), row.Facts[HomeRowItem.From]);
    }

    [Fact]
    public void A_decision_one_place_asks_for_keeps_its_reason_word()
    {
        var row = Shown(HomePages.Of(HomePages.Decision("need:a"))).Groups[0].Rows[0];

        Assert.Equal("Answer the question", row.SubLine);
        Assert.Equal(new RowFact(RowFactKind.Text, "question"), row.Facts[HomeRowItem.Why]);
    }

    [Fact]
    public void An_older_Sindris_answer_without_the_new_fields_still_shows()
    {
        var served = GoldenFiles.Node("home", "fixture").AsObject();
        _ = served.Remove("sources");
        foreach (var row in served["needsYou"]!.AsArray())
        {
            _ = row!.AsObject().Remove("decision");
            _ = row.AsObject().Remove("urgency");
        }

        var home = Shown(AwJson.Deserialize<HomeView>(Encoding.UTF8.GetBytes(served.ToJsonString()), SindriApiClient.Json).Value);

        Assert.Equal((6, null), (Keys(home).Length, home.SourceLine));
        Assert.All(home.Groups[0].Rows, r => Assert.Null(r.SubLine));
        home.Select(HomeSplit.Work);
        Assert.Equal("Nothing in Work", home.EmptyLine);
    }

    [Fact]
    public void The_new_fields_are_read_as_the_server_writes_them()
    {
        var served = GoldenFiles.Node("home", "fixture").AsObject();
        served["sources"] = JsonNode.Parse("""[{"name":"home-runs","state":"ok","lastGoodRead":"2026-12-17T09:09:00.0000000Z"},{"name":"home-lanes","state":"unavailable","lastGoodRead":null,"reason":"no aw-meta"}]""");
        served["needsYou"]![0]!["urgency"] = "blocking";
        served["needsYou"]![0]!["decision"] = JsonNode.Parse("""{"key":"meta:default/q3","digest":"00","facts":{"version":"1","head":null,"options":null},"surfaces":[{"source":"aw-meta-owner","ref":"q3"},{"source":"boards","ref":"c1"}],"seen":["version:1"],"urgency":"blocking","nextAction":"Answer the lane's question","card":"card:c1"}""");

        var page = AwJson.Deserialize<HomeView>(Encoding.UTF8.GetBytes(served.ToJsonString()), SindriApiClient.Json).Value;

        var decision = Assert.IsType<HomeDecisionView>(page.NeedsYou[0].Decision);
        Assert.Equal((2, "blocking", "Answer the lane's question", null, "card:c1"), (decision.Surfaces.Count, decision.Urgency, decision.NextAction, decision.Project, decision.Card));
        Assert.Equal([("home-runs", "ok"), ("home-lanes", "unavailable")], page.Sources!.Select(s => (s.Name, s.State)));
        Assert.Null(page.NeedsYou[1].Decision);
        Assert.Equal("blocking", page.NeedsYou[0].Urgency);
    }

    [Fact]
    public void Last_good_read_across_a_DST_transition_converts_in_the_owners_time_zone()
    {
        var dst = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            DateTime.MinValue.Date,
            DateTime.MaxValue.Date,
            TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), month: 3, week: 2, DayOfWeek.Sunday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), month: 11, week: 1, DayOfWeek.Sunday));
        var eastern = TimeZoneInfo.CreateCustomTimeZone("TestEastern", TimeSpan.FromHours(-5), "TestEastern", "EST", "EDT", [dst]);
        var lastReadUtc = new DateTimeOffset(2026, 3, 8, 4, 30, 0, TimeSpan.Zero); // 2026-03-07 23:30 EST (before spring-forward)
        var nowEdt = new DateTimeOffset(2026, 3, 8, 9, 0, 0, TimeSpan.FromHours(-4)); // 2026-03-08 09:00 EDT (after spring-forward)

        var home = new HomeRowsViewModel();
        home.Show([HomePages.Of(HomePages.Row("gh:a")) with { Sources = [Down("reviews", lastReadUtc)] }], nowEdt, eastern);

        Assert.Equal("Not up to date: reviews (last read 7 Mar 23:30)", home.SourceLine);
    }
}
