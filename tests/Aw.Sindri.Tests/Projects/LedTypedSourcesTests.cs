using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Projects;
using Aw.Sindri.Core.Projects.Cards;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Projects.Sources;
using Aw.Sindri.Core.Projects.TruthSources;
using Aw.Sindri.Core.Projects.Vocabulary;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.AttachProject;
using Aw.Sindri.Features.ChangeProject;
using Aw.Sindri.Features.ProjectFacts;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Projects;

/// <summary>#4509 PR 1: a Linear project the owner leads takes typed branches and work items. The led decision takes them and still refuses what Linear owns, 'project.led.noted' carries them, the led card shows them, and its health counts the PR on that branch.</summary>
[Lane(TestLane.Unit)]
public sealed class LedTypedSourcesTests
{
    private const string Item = "ITM-0123456789abcdef0123456789abcdef";
    private const string LedRefusal = "a project you lead takes notes, branches and work items here; edit everything else in Linear";
    private static readonly DateTimeOffset _now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly BranchSource _login = new("acme/api", "feat/login", IsPrefix: false);
    private readonly CommandId _command = new SequentialIdGenerator().New<CommandId>();
    private readonly ProjectWriteHarness _h = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ProjectHiddenRow Led(long version = 1, string? notes = null, IReadOnlyList<BranchSource>? branches = null, IReadOnlyList<string>? items = null) =>
        new(ProjectRows.LinearKey, Hidden: false, version, Sequence: 1, notes, branches, items);

    private Result<ProjectLedNoted> Decide(ProjectEdit edit, ProjectHiddenRow? current = null) =>
        ProjectDecisions.LedNotes(_command, ProjectRows.LinearKey, current, edit, current?.Version ?? 0);

    [Fact]
    public void A_led_edit_takes_branches_and_items_and_keeps_the_notes_it_does_not_name()
    {
        var noted = Decide(new ProjectEdit(Branches: [_login, _login with { Repo = " Acme/API " }], Items: [$" {Item} "]), Led(notes: "keep me")).Value;

        Assert.Equal([_login], noted.Branches);
        Assert.Equal([Item], noted.Items);
        Expect.Equal(("keep me", 2L), (noted.Notes, noted.Version));
    }

    [Fact]
    public void A_led_notes_only_edit_leaves_the_typed_lists_out_of_the_event()
    {
        var noted = Decide(new ProjectEdit(Notes: "new"), Led(branches: [_login])).Value;

        Assert.Null(noted.Branches);
        Assert.Null(noted.Items);
    }

    [Fact]
    public void A_led_edit_follows_the_typed_source_rules()
    {
        var bad = Decide(new ProjectEdit(Branches: [new BranchSource("acme/api", "feat..x", IsPrefix: false)])).Error;
        var many = Decide(new ProjectEdit(Items: [.. Enumerable.Range(1, 21).Select(static n => "ITM-" + n.ToString("x32", System.Globalization.CultureInfo.InvariantCulture))])).Error;

        Assert.StartsWith("branches:", bad.Message, StringComparison.Ordinal);
        Assert.StartsWith("items:", many.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_led_edit_still_refuses_links_and_every_field_Linear_owns_and_says_what_it_takes()
    {
        ProjectEdit[] linearOwned = [new(Links: ["https://example.com/a"], Branches: [_login]), new(Name: "Mine"), new(State: ProjectState.Done), new(ClearState: true), new(Target: new DateOnly(2027, 1, 1)), new(ClearTarget: true)];

        Assert.All(linearOwned, edit =>
        {
            var refused = Decide(edit).Error;
            Expect.Equal(SindriErrors.ProjectInvalid.Code, refused.Code);
            Assert.Contains(LedRefusal, refused.Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void An_empty_led_edit_names_every_field_it_takes() =>
        Assert.Equal("change: nothing to change (give notes, branches or items)", Decide(new ProjectEdit()).Error.Message);

    [Fact]
    public void The_event_leaves_unnamed_lists_out_so_it_reads_like_an_old_event_and_an_old_event_reads_as_no_change()
    {
        var plain = Recorded(new ProjectLedNoted(_command, ProjectRows.LinearKey, "n", 1));
        var typed = Recorded(new ProjectLedNoted(_command, ProjectRows.LinearKey, "n", 1, [_login], []));

        Assert.DoesNotContain("branches", plain.Envelope.Payload, StringComparison.Ordinal);
        Assert.Contains("\"branches\":[{\"repo\":\"acme/api\",\"name\":\"feat/login\",\"prefix\":false}]", typed.Envelope.Payload, StringComparison.Ordinal);
        Assert.Contains("\"items\":[]", typed.Envelope.Payload, StringComparison.Ordinal);
        var read = _h.Payload<ProjectLedNoted>(typed);
        Assert.Equal([_login], read.Branches);
        Assert.Empty(read.Items!);
    }

    [Fact]
    public void The_led_card_shows_its_typed_sources_and_a_card_whose_row_has_none_shows_none()
    {
        var other = ProjectRows.Fact(key: "linear:project/other", leadIsOwner: true);
        var page = Page([ProjectRows.Fact(leadIsOwner: true), other], [Led(branches: [_login], items: [Item]), new ProjectHiddenRow(other.Key, Hidden: false, Version: 1, Sequence: 2, Notes: "old row")]);

        var led = page.Projects.Single(static c => c.Key == ProjectRows.LinearKey);
        Assert.Equal([_login], led.Branches);
        Assert.Equal([Item], led.Items);
        var plain = page.Projects.Single(c => c.Key == other.Key);
        Assert.Null(plain.Branches);
        Assert.Null(plain.Items);
    }

    [Fact]
    public async Task The_led_projects_health_counts_the_pr_on_its_typed_branch()
    {
        var page = Page([ProjectRows.Fact(leadIsOwner: true)], [Led(branches: [_login])]);
        var facts = new PullsFacts([Pull(1, "feat/login"), Pull(2, "feat/other")]);

        var attached = await ProjectTruthPage.Attach(page, new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal), facts, Token, _now);

        Assert.Equal(["acme/api"], Assert.Single(facts.Asked).Repos);
        Assert.Equal([1], attached.Projects.Single().Truth.OpenPrs.Select(static p => p.Number));
    }

    [Fact]
    public async Task Project_edit_of_a_led_project_with_a_branch_stores_it_and_the_card_shows_it()
    {
        await _h.Lease();
        _h.OwnerLeads();
        await _h.SeedLedNotes(version: 1, notes: "from before");
        using var human = _h.Human();

        var result = await _h.Change().Handle(new ChangeProjectRequest(ProjectRows.LinearKey, 1, new ProjectEdit(Branches: [_login])), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var payload = _h.Payload<ProjectLedNoted>(Assert.Single(_h.Slice.Store.Events));
        Expect.Equal(("from before", 2L), (payload.Notes, payload.Version));
        Assert.Equal([_login], payload.Branches);
        await _h.Views.Fold(EventTypes.ProjectLedNoted, payload);
        var row = (await _h.Views.Views.Get<ProjectHiddenRow>(ViewNames.ProjectHidden, ProjectRows.LinearKey, Token)).Value!;
        Assert.Equal([_login], Page([ProjectRows.Fact(leadIsOwner: true)], [row]).Projects.Single().Branches);
    }

    [Fact]
    public async Task A_led_edit_naming_a_link_is_refused_and_records_nothing()
    {
        await _h.Lease();
        _h.OwnerLeads();
        using var human = _h.Human();

        var result = await _h.Change().Handle(new ChangeProjectRequest(ProjectRows.LinearKey, 0, new ProjectEdit(Links: ["https://example.com/a"])), Token);

        Assert.Contains(LedRefusal, result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_h.Slice.Store.Events);
    }

    [Fact]
    public async Task Attaching_a_project_that_stopped_being_led_keeps_its_typed_sources_unless_new_ones_are_typed()
    {
        await _h.Lease();
        await _h.Views.Fold(EventTypes.ProjectLedNoted, new ProjectLedNoted(_command, ProjectRows.LinearKey, Notes: null, Version: 1, [_login], [Item]));
        using var human = _h.Human();

        var kept = await _h.Attach().Handle(new AttachProjectRequest(Linear: ProjectRows.LinearKey, Items: []), Token);

        Assert.True(kept.IsSuccess, kept.IsError ? kept.Error.ToString() : null);
        var attached = _h.Payload<ProjectAttached>(Assert.Single(_h.Slice.Store.Events));
        Assert.Equal([_login], attached.Branches);
        Assert.Empty(attached.Items!);
    }

    private static ProjectsPage Page(LinearProjectFact[] facts, IReadOnlyList<ProjectHiddenRow> hidden) =>
        ProjectCards.Build(new ProjectPageInputs([], hidden, new ProjectFactsSnapshot(Owner: null, facts, facts, ["ENG"], FirstReadDone: true), Results.Success<IReadOnlyList<ProjectSourceFreshness>>([]), LinearConfigured: true), _now, all: false);

    private LedgerEvent Recorded(ProjectLedNoted noted) => Views.Recorded.Of(_h.Slice.Events, EventTypes.ProjectLedNoted, noted, 1);

    private static ReviewPull Pull(int number, string head) =>
        new("acme/api", number, "PR", "sam", Draft: false, _now.AddDays(-5), _now.AddDays(-1), "abc", [], [], ReviewersRead: true, [], "https://github.com/acme/api/pull/" + number.ToString(System.Globalization.CultureInfo.InvariantCulture), Mergeable: null, HeadRef: head);

    private sealed class PullsFacts(IReadOnlyList<ReviewPull> pulls) : IProjectTruthFacts
    {
        internal List<ProjectSources> Asked { get; } = [];

        public ValueTask<Result<ProjectTruthFacts>> Read(ProjectSources union, CancellationToken cancellationToken)
        {
            Asked.Add(union);
            Result<ProjectTruthFacts> facts = new ProjectTruthFacts(pulls, new Dictionary<string, ReviewSummary>(StringComparer.Ordinal), [], [], Owner: null);
            return ValueTask.FromResult(facts);
        }
    }
}
