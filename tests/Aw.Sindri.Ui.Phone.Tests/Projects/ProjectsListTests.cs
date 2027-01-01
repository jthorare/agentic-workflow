using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Projects;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Phone.Tests.Projects;

[Lane(TestLane.Unit)]
public sealed class ProjectsListTests
{
    private readonly ProjectsRig _rig = new();

    private IEnumerable<string> Names => _rig.Tab.Lines.OfType<PhoneProjectRow>().Select(static r => r.Title);

    private IEnumerable<string> Headings => _rig.Tab.Lines.OfType<ProjectHeading>().Select(static h => h.Text);

    [Fact]
    public void Each_part_holds_its_own_projects_and_the_badge_counts_what_waits_on_the_owner() => UiPump.Run(async () =>
    {
        _rig.Serve(
            ProjectsRig.Card("prj_1", "Export", truth: ProjectsRig.Truth(1, 2, waits: true)), ProjectsRig.Card("prj_2", "Dark mode", origin: "attached"), ProjectsRig.Card("prj_3", "Billing"));
        _rig.Sindri.On(ProjectsRig.Queue, ProjectsRig.QueueOf(connected: true, "AW-1", "AW-2"));
        await _rig.Tab.Load();

        Assert.Equal(["Export"], Names, StringComparer.Ordinal);
        Assert.Equal("1", _rig.Tab.Badge);
        Assert.Equal(["Needs Me 1", "My Work 2", "All 3", "Triage 2"], _rig.Tab.Views.Select(static v => v.Label), StringComparer.Ordinal);
        _rig.Tab.Turn(ProjectView.MyWork);
        Assert.Equal(["Billing", "Export"], Names.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        _rig.Tab.Turn(ProjectView.Triage);
        Assert.Empty(_rig.Tab.Lines);
        Assert.Equal(["AW-1", "AW-2"], _rig.Tab.Triage.Rows.Select(static r => r.Key), StringComparer.Ordinal);
    });

    [Fact]
    public void Finished_and_Hidden_are_closed_folds_that_a_search_looks_into() => UiPump.Run(async () =>
    {
        _rig.Sindri.On(ProjectsRig.List, ProjectsRig.ListOf([ProjectsRig.Card("prj_1", "Export")], ProjectsRig.Card("prj_8", "Old search", state: "done"), ProjectsRig.Card("prj_9", "Spike", origin: "led")));
        await _rig.Tab.Load();
        Assert.Contains("?all=true", _rig.Sindri.Queries, StringComparer.Ordinal);
        _rig.Tab.Turn(ProjectView.All);
        Assert.Equal(["Export"], Names, StringComparer.Ordinal);
        Assert.Equal(["In progress 1", "Finished 1", "Hidden 1"], Headings, StringComparer.Ordinal);

        _rig.Tab.Search = "spike";
        Assert.Equal(["Spike"], Names, StringComparer.Ordinal);
        Assert.Equal(["Hidden 1"], Headings, StringComparer.Ordinal);

        _rig.Tab.Search = "nothing like it";
        Assert.True(_rig.Tab.IsNoMatch);
        await _rig.Tab.ClearSearch.Run();
        Assert.Null(_rig.Tab.Empty);
        Assert.Equal(["Export"], Names, StringComparer.Ordinal);
        await _rig.Tab.Lines.OfType<ProjectHeading>().First(static h => h.IsFold).Toggle!.Run();
        Assert.Equal(["Export", "Old search"], Names, StringComparer.Ordinal);
    });

    [Theory]
    [InlineData("Name", new[] { "A", "B", "C" })]
    [InlineData("Target", new[] { "B", "A", "C" })]
    [InlineData("Progress", new[] { "C", "A", "B" })]
    public void A_sort_orders_the_projects(string sort, string[] order) => UiPump.Run(async () =>
    {
        _rig.Serve(
            ProjectsRig.Card("prj_1", "A", target: "2026-03-01", truth: ProjectsRig.Truth(1, 4, waits: false)),
            ProjectsRig.Card("prj_2", "B", target: "2026-02-01"),
            ProjectsRig.Card("prj_3", "C", truth: ProjectsRig.Truth(3, 4, waits: false)));
        await _rig.Tab.Load();
        _rig.Tab.Turn(ProjectView.All);
        await _rig.Tab.Groups.Single(static g => string.Equals(g.Label, "None", StringComparison.Ordinal)).Open.Run();
        await _rig.Tab.Sorts.Single(s => string.Equals(s.Label, sort, StringComparison.Ordinal)).Open.Run();
        Assert.Equal(order, Names, StringComparer.Ordinal);
        Assert.Empty(Headings);
        await _rig.Tab.Groups.Single(static g => string.Equals(g.Label, "Health", StringComparison.Ordinal)).Open.Run();
        Assert.Equal(["At risk 2", "No open PRs 1"], Headings, StringComparer.Ordinal);
    });

    [Fact]
    public void A_read_keeps_the_row_the_choice_and_what_was_read_when_it_fails() => UiPump.Run(async () =>
    {
        var sheet = await _rig.Open("prj_2");
        var row = _rig.Tab.Lines.OfType<PhoneProjectRow>().First();
        await _rig.Tab.Load();
        Assert.Same(row, _rig.Tab.Lines.OfType<PhoneProjectRow>().First());
        Assert.Same(sheet, _rig.Sheet);

        _rig.Sindri.Drop(ProjectsRig.List);
        await _rig.Tab.Load();
        Assert.NotNull(_rig.Tab.Problem);
        Assert.Equal(2, Names.Count());
        _rig.Serve(ProjectsRig.Card("prj_1", "Export"));
        await _rig.Tab.Reload.Run();
        Assert.Null(_rig.Tab.Problem);
        Assert.True(_rig.Tab.Panes.IsGone);
    });

    [Fact]
    public void Going_to_Triage_and_back_finds_the_picked_project_again() => UiPump.Run(async () =>
    {
        _ = await _rig.Open("prj_2");
        _rig.Tab.Panes.IsWide = true;
        _rig.Tab.Turn(ProjectView.Triage);
        Assert.False(_rig.Tab.Panes.IsSplit);
        _rig.Tab.Turn(ProjectView.All);
        Assert.Equal("prj_2", _rig.Sheet.Id);
        Assert.Equal(["Dark mode"], _rig.Tab.Lines.OfType<PhoneProjectRow>().Where(static r => r.IsOn).Select(static r => r.Title), StringComparer.Ordinal);
    });

    [Fact]
    public void An_older_Sindri_is_told_apart_from_an_empty_page() => UiPump.Run(async () =>
    {
        _rig.Sindri.On(ProjectsRig.List, "{}", HttpStatusCode.NotFound);
        await _rig.Tab.Load();
        Assert.Equal("Update Sindri on Studio to use Projects.", _rig.Tab.Problem);
        Assert.Null(_rig.Tab.Empty);
        _rig.Serve();
        await _rig.Tab.Load();
        Assert.Null(_rig.Tab.Problem);
        Assert.Equal("Nothing waits on you", _rig.Tab.Empty);
    });

    [Fact]
    public void VoiceOver_hears_the_health_and_the_progress_in_words() => UiPump.Run(async () =>
    {
        _rig.Serve(ProjectsRig.Card("prj_1", "Export", truth: ProjectsRig.Truth(1, 4, waits: true)));
        await _rig.Tab.Load();
        var spoken = _rig.Tab.Lines.OfType<PhoneProjectRow>().Single().Spoken;
        Assert.StartsWith("Export, In progress, At risk, Waits on you, 1 of 4 work items done", spoken, StringComparison.Ordinal);
    });

    [Fact]
    public void The_doors_lead_to_the_other_tabs() => UiPump.Run(async () =>
    {
        _rig.Serve(ProjectsRig.Card("linear:project/1", "Export", origin: "led", truth: ProjectsRig.Truth(1, 2, waits: true)));
        var sheet = await _rig.Open("linear:project/1");
        Assert.Equal(["CI red", "Waiting on review"], sheet.Prs.Select(static g => g.Heading), StringComparer.Ordinal);
        await sheet.Prs[0].Prs[0].Open.Run();
        await sheet.StartAgent.Run();
        await sheet.AskMate.Run();
        Assert.Equal(["review acme/shop#9", "tab Reviews", "start shop Work on the project Export.", "mate About the project Export: ", "tab Mate"], _rig.Went, StringComparer.Ordinal);

        _rig.Went.Clear();
        _rig.Refuse("POST /sindri/boards", "SND-BOARD-001", HttpStatusCode.BadRequest);
        await sheet.CreateBoard.Run();
        Assert.Contains("No board was made.", sheet.Problem, StringComparison.Ordinal);
        Assert.Empty(_rig.Went);
        _rig.Sindri.On("POST /sindri/boards", """{"board":{"id":"brd_7","name":"Export","columns":[],"autoMove":false},"accepted":null}""");
        await sheet.CreateBoard.Run();
        Assert.Equal(["board brd_7 -", "tab Boards"], _rig.Went, StringComparer.Ordinal);
        Assert.Contains("\"projectKey\":\"linear:project/1\"", _rig.Sindri.Sent[^1], StringComparison.Ordinal);
    });
}
