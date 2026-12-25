using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Linear;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>Work &gt; Linear ownership scope picker (#5258): My work default, independent scopes, preference persistence, All states, and plain match reasons.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearWorkScopeTests
{
    private readonly LinearFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Opens_on_My_work_scope_and_sends_my_work_in_the_query()
    {
        var work = await _f.Shown(Token);

        Assert.Equal("Scope", work.Scope.Label);
        Assert.Equal(["My work", "Assigned to me", "Projects I lead"], work.Scope.Choices.Select(static c => c.Text), StringComparer.Ordinal);
        Assert.Equal((UiPreferences.ScopeMyWork, "My work"), (work.ActiveScope, work.Mine.Heading));
        Assert.All(_f.Server.LinearQueries, static q => Assert.Equal(UiPreferences.ScopeMyWork, q.Scope));
    }

    [Fact]
    public async Task Picking_a_scope_updates_heading_reloads_and_remembers_in_preferences()
    {
        var work = await _f.Shown(Token);

        work.PickScope(UiPreferences.ScopeProjects);
        await work.Reading;
        await _f.Prefs.Flush();

        Assert.Equal((UiPreferences.ScopeProjects, "Projects I lead"), (work.ActiveScope, work.Mine.Heading));
        Assert.All(_f.Server.LinearQueries.TakeLast(2), static q => Assert.Equal(UiPreferences.ScopeProjects, q.Scope));

        var next = _f.Work();
        await next.Restore(Token);

        Assert.Equal((UiPreferences.ScopeProjects, "Projects I lead"), (next.ActiveScope, next.Mine.Heading));
    }

    [Fact]
    public void Preferences_round_trip_linear_scope_and_clamp_unknown_to_my_work()
    {
        var written = PreferencesJson.Write(UiPreferences.Defaults with { LinearScope = UiPreferences.ScopeProjects });
        var unknown = PreferencesJson.Read("""{"version":1,"linearScope":"bogus"}"""u8);

        Assert.Equal(UiPreferences.ScopeProjects, PreferencesJson.Read(written).LinearScope);
        Assert.Equal(UiPreferences.ScopeMyWork, unknown.LinearScope);
    }

    [Fact]
    public async Task Clear_filters_keeps_the_picked_scope_and_resets_the_other_filters()
    {
        var work = await _f.Shown(Token);
        work.PickScope(UiPreferences.ScopeAssigned);
        await work.Reading;
        work.Filter("team").Pick("ENG");
        await work.Reading;

        work.ClearFilters();
        await work.Reading;

        Assert.False(work.HasFilters);
        Assert.Equal(UiPreferences.ScopeAssigned, work.ActiveScope);
        Assert.All(_f.Server.LinearQueries.TakeLast(2), static q => Assert.Equal((UiPreferences.ScopeAssigned, (string?)null), (q.Scope, q.Team)));
    }

    [Fact]
    public async Task State_filter_offers_All_states_and_sends_all_in_the_query()
    {
        var work = await _f.Shown(Token);

        Assert.Contains("All states", work.Filter("state").Choices.Select(static c => c.Text), StringComparer.Ordinal);
        work.Filter("state").Pick("all");
        await work.Reading;

        Assert.All(_f.Server.LinearQueries.TakeLast(2), static q => Assert.Equal("all", q.State));
    }

    [Fact]
    public async Task Row_shows_plain_match_reason_for_assigned_and_led_project()
    {
        var body = LinearFixture.Golden("mine");
        body["rows"]![0]!["matchedBy"] = new JsonArray("assigned", "project");
        body["rows"]![0]!["project"]!["name"] = "Sync\u202E worker";
        body["rows"]![1]!["matchedBy"] = new JsonArray("project");
        body["rows"]![2]!["matchedBy"] = new JsonArray("assigned");
        _f.Mine = LinearFixture.Served(body);

        var work = await _f.Shown(Token);

        Assert.Equal((true, "Assigned · Project: Sync worker"), (work.Mine.Rows[0].HasMatchReason, work.Mine.Rows[0].MatchReasonText));
        Assert.Equal((true, "Project: Sync worker"), (work.Mine.Rows[1].HasMatchReason, work.Mine.Rows[1].MatchReasonText));
        Assert.Equal((true, "Assigned to me"), (work.Mine.Rows[2].HasMatchReason, work.Mine.Rows[2].MatchReasonText));
        Assert.Contains("Assigned · Project: Sync worker", work.Mine.Rows[0].Name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_group_message_matches_the_active_scope()
    {
        _f.Mine = LinearFixture.Nothing("mine");
        _f.Teams = LinearFixture.Nothing("teams");
        var work = await _f.Shown(Token);
        var myWorkEmpty = work.Mine.Empty;

        work.PickScope(UiPreferences.ScopeAssigned);
        await work.Reading;
        var assignedEmpty = work.Mine.Empty;

        work.PickScope(UiPreferences.ScopeProjects);
        await work.Reading;
        var projectsEmpty = work.Mine.Empty;

        Assert.Equal("No open issues assigned to you or in projects you lead", myWorkEmpty);
        Assert.Equal("No open issues assigned to you", assignedEmpty);
        Assert.Equal("No open issues in projects you lead", projectsEmpty);
    }

    [Fact]
    public void LinearRoutes_includes_scope_when_set_and_omits_when_null()
    {
        Assert.Equal("/sindri/linear/issues?group=mine", LinearRoutes.IssueList(new LinearIssueQuery("mine")));
        Assert.Equal("/sindri/linear/issues?group=mine&scope=my-work", LinearRoutes.IssueList(new LinearIssueQuery("mine", Scope: UiPreferences.ScopeMyWork)));
    }
}
