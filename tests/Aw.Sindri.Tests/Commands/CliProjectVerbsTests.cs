using System.Globalization;
using System.Net;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects;
using Aw.Sindri.Core.Projects.Cards;
using Aw.Sindri.Core.Projects.Truth;
using Aw.Sindri.Core.Projects.Vocabulary;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.GetProject;
using Aw.Sindri.Features.ListProjects;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Projects;

namespace Aw.Sindri.Tests.Commands;

/// <summary>The project write verbs (projects page spec §5.3): project add, edit, remove, hide and unhide.</summary>
public sealed class CliProjectVerbsTests : IDisposable
{
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly string[] _addParts = ["\"name\":\"Kitchen\"", "\"state\":\"inProgress\"", "\"links\":[\"https://example.com/a\",\"https://example.com/b\"]", "\"notes\":\"tile\"", "\"target\":\"2026-12-01\""];
    private static readonly string[] _showParts = ["  notes: tile\n", "  version: 4\n", "  Plan: https://example.com/plan\n"];
    private static readonly string[] _editParts = ["\"version\":3", "\"clearState\":true", "\"notes\":\"n\""];
    private static readonly string[] _forms = ["sindri projects ", "sindri project show ", "sindri project add ", "sindri project edit ", "sindri project remove ", "sindri project hide ", "sindri project unhide "];
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IHumanTokenStore Human => InMemoryHumanTokenStore.WithToken();

    private static string Id => ProjectRows.HandMadeId.Value;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private static ProjectAccepted Accepted(string project, long version, string name, long sequence) =>
        new(new CommandAccepted(new SequentialIdGenerator().New<CommandId>(), sequence), project, version, name);

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_add_posts_the_fields_and_prints_the_new_id_and_name()
    {
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, Accepted(Id, 1, "Kitchen", 9));

        var code = await Verbs(api).Run(["project", "add", "--name", "Kitchen", "--link", "https://example.com/a", "--link", "https://example.com/b", "--state", "in-progress", "--notes", "tile", "--target", "2026-12-01"], Token);

        Assert.Equal((0, $"{Id} attached: Kitchen (sequence 9)\n"), (code, _out.ToString().ReplaceLineEndings("\n")));
        var body = api.Calls[^1].Body;
        Assert.All(_addParts, part => Assert.Contains(part, body, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_add_a_linear_key_sends_it_as_typed()
    {
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, Accepted(ProjectRows.LinearId.Value, 1, ProjectRows.LinearKey, 4));

        var code = await Verbs(api).Run(["project", "add", "--linear", ProjectRows.LinearKey], Token);

        Assert.Equal((0, $"{ProjectRows.LinearId.Value} attached: {ProjectRows.LinearKey} (sequence 4)\n"), (code, _out.ToString().ReplaceLineEndings("\n")));
        Assert.Contains($"\"linear\":\"{ProjectRows.LinearKey}\"", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_add_json_prints_the_answer()
    {
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, Accepted(Id, 1, "Kitchen", 9));

        var code = await Verbs(api).Run(["project", "add", "--name", "Kitchen", "--json"], Token);

        Assert.Equal(0, code);
        Assert.Contains($"\"project\":\"{Id}\"", _out.ToString(), StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("add")]
    [InlineData("add --name Kitchen --linear linear:project/abc")]
    public async Task Cli_project_add_needs_exactly_one_of_linear_and_name(string line)
    {
        var api = new RoutedApi();

        var code = await Verbs(api).Run(["project", .. line.Split(' ')], Token);

        Assert.Equal(2, code);
        Assert.Contains("SND-CLI-003", _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(api.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_edit_posts_the_version_and_the_clear_flags()
    {
        var api = new RoutedApi().On($"/sindri/projects/{Id}/change", HttpStatusCode.OK, Accepted(Id, 4, "Kitchen", 12));

        var code = await Verbs(api).Run(["project", "edit", Id, "--version", "3", "--clear-state", "--notes", "n"], Token);

        Assert.Equal((0, $"{Id} changed (sequence 12)\n"), (code, _out.ToString().ReplaceLineEndings("\n")));
        Assert.All(_editParts, part => Assert.Contains(part, api.Calls[^1].Body, StringComparison.Ordinal));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("--notes")]
    [InlineData("--note")]   // the old name, an alias for one release (owner q158)
    public async Task Cli_project_add_and_edit_take_notes_under_both_names_and_keep_the_line_breaks(string flag)
    {
        var api = new RoutedApi()
            .On("/sindri/projects", HttpStatusCode.OK, Accepted(Id, 1, "Kitchen", 9))
            .On($"/sindri/projects/{Id}/change", HttpStatusCode.OK, Accepted(Id, 4, "Kitchen", 12));

        var added = await Verbs(api).Run(["project", "add", "--name", "Kitchen", flag, "tile\nsink"], Token);
        var addBody = api.Calls[^1].Body;
        var edited = await Verbs(api).Run(["project", "edit", Id, "--version", "3", flag, "tile\nsink"], Token);

        Assert.Equal((0, 0), (added, edited));
        Assert.Contains("\"notes\":\"tile\\nsink\"", addBody, StringComparison.Ordinal);
        Assert.Contains("\"notes\":\"tile\\nsink\"", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_edit_of_a_led_project_posts_notes_to_its_escaped_Linear_key()
    {
        const string Key = "linear:project/6f2a9c1e-7b34-4d58-9e0a-3c5d8b1f2a47";
        var api = new RoutedApi().On($"/sindri/projects/{Uri.EscapeDataString(Key)}/change", HttpStatusCode.OK, Accepted(Key, 1, Key, 12));

        var code = await Verbs(api).Run(["project", "edit", Key, "--version", "0", "--notes", "call them"], Token);

        Assert.Equal(0, code);
        Assert.Contains("\"notes\":\"call them\"", api.Calls[^1].Body, StringComparison.Ordinal);
        Assert.Contains("\"version\":0", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("--clear-notes")]
    [InlineData("--clear-note")]
    public async Task Cli_project_edit_clears_the_notes_under_both_flag_names(string flag)
    {
        var api = new RoutedApi().On($"/sindri/projects/{Id}/change", HttpStatusCode.OK, Accepted(Id, 4, "Kitchen", 12));

        var code = await Verbs(api).Run(["project", "edit", Id, "--version", "3", flag], Token);

        Assert.Equal(0, code);
        Assert.Contains("\"clearNotes\":true", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_write_without_a_version_reads_the_projects_version_first_and_sends_it()
    {
        var api = new RoutedApi()
            .On($"/sindri/projects/{Id}", HttpStatusCode.OK, Shown(Card(Id, "Kitchen", version: 5), hidden: false))
            .On($"/sindri/projects/{Id}/change", HttpStatusCode.OK, Accepted(Id, 6, "Kitchen", 12))
            .On($"/sindri/projects/{Id}/detach", HttpStatusCode.OK, Accepted(Id, 6, "Kitchen", 13));

        var edited = await Verbs(api).Run(["project", "edit", Id, "--notes", "n"], Token);
        var editBody = api.Calls[^1].Body;
        var removed = await Verbs(api).Run(["project", "remove", Id], Token);

        Assert.Equal((0, 0), (edited, removed));
        Assert.Equal(string.Join(',', ["GET /sindri/status", $"GET /sindri/projects/{Id}", $"POST /sindri/projects/{Id}/change", "GET /sindri/status", $"GET /sindri/projects/{Id}", $"POST /sindri/projects/{Id}/detach"]), string.Join(',', api.Calls.Select(static c => $"{c.Method} {c.Path}")));
        Assert.Contains("\"version\":5", editBody, StringComparison.Ordinal);
        Assert.Equal("""{"version":5}""", api.Calls[^1].Body);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_write_whose_version_read_fails_is_that_error_and_posts_nothing()
    {
        var api = new RoutedApi();

        var code = await Verbs(api).Run(["project", "remove", Id], Token);

        Assert.Equal(2, code);
        Assert.DoesNotContain(api.Calls, static c => c.Method == "POST");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_projects_prints_one_flat_line_per_card_finished_and_hidden_ones_too_then_the_freshness()
    {
        var at = new DateTimeOffset(2026, 10, 28, 9, 30, 0, TimeSpan.Zero);
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, new ListProjectsResponse(
            _fine, Empty: null, Viewer: null, [new ProjectFreshnessRow("linear-projects", ProjectFreshnessState.Ok, "synced 4 min ago", at)],
            [Card("linear:project/a", "Checkout rewrite", state: ProjectState.InProgress, issues: 12, at: at), Card(Id, "Kitchen", counting: true), Card("linear:project/b", "Legacy", state: null, issues: null)],
            [Card("linear:project/c", "Old launch", state: ProjectState.Done, issues: 0, at: at)],
            [Card("linear:project/d", "Muted", state: ProjectState.Paused, issues: 1, at: at)]));

        var code = await Verbs(api).Run(["projects"], Token);

        Assert.Equal(0, code);
        Assert.Equal(
            "linear:project/a  in-progress  Checkout rewrite  12 issues  2026-10-28T09:30:00Z\n" +
            $"{Id}  planned  Kitchen  counting…  -\n" +
            "linear:project/b  -  Legacy  -  -\n" +
            "linear:project/c  done  Old launch  0 issues  2026-10-28T09:30:00Z\n" +
            "linear:project/d  hidden  Muted  1 issues  2026-10-28T09:30:00Z\n" +
            "linear-projects synced 4 min ago\n",
            _out.ToString().ReplaceLineEndings("\n"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_projects_all_asks_for_every_finished_project_and_the_empty_sentence_is_printed()
    {
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, new ListProjectsResponse(_fine, "No projects yet.", Viewer: null, [], [], [], []));

        var code = await Verbs(api).Run(["projects", "--all"], Token);

        Assert.Equal((0, "No projects yet.\n", "?all=true"), (code, _out.ToString().ReplaceLineEndings("\n"), api.Calls[^1].Query));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_projects_json_prints_the_answer_as_the_route_gave_it()
    {
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, new ListProjectsResponse(_fine, Empty: null, Viewer: null, [], [Card(Id, "Kitchen")], [], []));

        var code = await Verbs(api).Run(["projects", "--json"], Token);

        Assert.Equal(0, code);
        Assert.Contains($"\"id\":\"{Id}\"", _out.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_projects_exits_1_while_the_views_stall()
    {
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, new ListProjectsResponse(_fine with { Stalled = true }, "Views are stalled.", Viewer: null, [], [], [], []));

        var code = await Verbs(api).Run(["projects"], Token);

        Assert.Equal((1, "Views are stalled.\n"), (code, _out.ToString().ReplaceLineEndings("\n")));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_show_prints_the_card_in_full_with_its_links()
    {
        var api = new RoutedApi().On($"/sindri/projects/{Id}", HttpStatusCode.OK, Shown(Card(Id, "Kitchen", version: 4, notes: "tile", links: [new ProjectLink("Plan", "https://example.com/plan")]), hidden: false));

        var code = await Verbs(api).Run(["project", "show", Id], Token);

        var text = _out.ToString().ReplaceLineEndings("\n");
        Assert.Equal(0, code);
        Assert.StartsWith($"{Id}  planned  Kitchen", text, StringComparison.Ordinal);
        Assert.All(_showParts, part => Assert.Contains(part, text, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_show_of_an_unknown_project_is_SND_PROJECT_404_and_exits_2()
    {
        var api = new RoutedApi().OnRaw($"/sindri/projects/{Id}", HttpStatusCode.NotFound, """{"type":"about:blank","title":"SND-PROJECT-404","status":404,"detail":"No such project"}""");

        var code = await Verbs(api).Run(["project", "show", Id], Token);

        Assert.Equal(2, code);
        Assert.Contains("SND-PROJECT-404", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_reads_say_the_control_plane_is_not_running_with_exit_1()
    {
        using var client = new ControlPlaneClient(new FakeControlPlaneProbe(), SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), Human, _ => ValueTask.FromResult((RepoName?)null)), handler: new RoutedApi());
        var verbs = new ProjectVerbs(client, new Output(_out, _error, SliceHarness.Json), (_, _) => Task.FromResult<Kernel.Error?>(null));

        var code = await verbs.Run(["projects", "--no-start"], Token);

        Assert.Equal(1, code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_remove_posts_the_detach()
    {
        var api = new RoutedApi().On($"/sindri/projects/{Id}/detach", HttpStatusCode.OK, Accepted(Id, 2, "Kitchen", 15));

        var code = await Verbs(api).Run(["project", "remove", Id, "--version", "1"], Token);

        Assert.Equal((0, $"{Id} removed (sequence 15)\n"), (code, _out.ToString().ReplaceLineEndings("\n")));
        Assert.Equal("""{"version":1}""", api.Calls[^1].Body);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_hide_and_unhide_post_the_key_and_the_hide_version()
    {
        var api = new RoutedApi().On("/sindri/projects/hide", HttpStatusCode.OK, Accepted(ProjectRows.LinearKey, 1, ProjectRows.LinearKey, 6));

        var hid = await Verbs(api).Run(["project", "hide", ProjectRows.LinearKey, "--version", "0"], Token);
        var hidBody = api.Calls[^1].Body;
        var shown = await Verbs(api).Run(["project", "unhide", ProjectRows.LinearKey, "--version", "1"], Token);

        Assert.Equal((0, 0), (hid, shown));
        Assert.Equal($"{ProjectRows.LinearKey} hidden (sequence 6)\n{ProjectRows.LinearKey} unhidden (sequence 6)\n", _out.ToString().ReplaceLineEndings("\n"));
        Assert.Equal($$"""{"linear":"{{ProjectRows.LinearKey}}","hidden":true,"version":0}""", hidBody);
        Assert.Contains("\"hidden\":false", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("add --name K --state nope", "SND-PROJECT-004 state:")]
    [InlineData("add --name K --target 12/01/2026", "SND-PROJECT-004 target:")]
    [InlineData("edit nope --version 1 --notes x", "SND-CLI-003")]
    [InlineData("edit prj_x --version one", "SND-CLI-003")]
    [InlineData("remove --version 1", "SND-CLI-003")]
    [InlineData("add --name", "SND-CLI-003")]
    [InlineData("frobnicate", "SND-CLI-")]
    public async Task A_bad_argument_exits_2_before_any_call(string line, string said)
    {
        var api = new RoutedApi();

        var code = await Verbs(api).Run(["project", .. line.Split(' ')], Token);

        Assert.Equal(2, code);
        Assert.Contains(said, _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(api.Calls);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("tomorrow")]
    [InlineData("fri")]
    [InlineData("12-05")]
    [InlineData("2026-12-01")]
    public async Task Target_reads_the_same_words_as_todo_due(string word)
    {
        var today = new DateOnly(2026, 11, 12);
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, Accepted(Id, 1, "Kitchen", 9));

        var code = await Verbs(api, today).Run(["project", "add", "--name", "Kitchen", "--target", word], Token);

        var expected = Kernel.Dates.DueWords.Resolve(word, today).Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Assert.Equal(0, code);
        Assert.Contains($"\"target\":\"{expected}\"", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Target_with_an_unreadable_word_is_refused_and_names_the_accepted_forms()
    {
        var api = new RoutedApi();

        var code = await Verbs(api, new DateOnly(2026, 11, 12)).Run(["project", "add", "--name", "K", "--target", "someday"], Token);

        Assert.Equal(2, code);
        Assert.Contains("SND-PROJECT-004 target: 'someday'", _error.ToString(), StringComparison.Ordinal);
        Assert.Contains(Kernel.Dates.DueWords.Resolve("someday", new DateOnly(2026, 11, 12)).Error.Message, _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(api.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_projects_prints_the_pr_and_agent_counts_and_the_health_of_a_hand_made_project()
    {
        var truth = new ProjectTruth([Pr(1, ProjectPrState.CiRed), Pr(2, ProjectPrState.Ready)], OpenItems: 3, DoneItems: 1, TotalItems: 4, RunningAgents: 2, new ProjectTruthHealth(ProjectTruthLevel.AtRisk, "At risk: 1 of 2 PRs red"), BlockedOnYou: false);
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, new ListProjectsResponse(_fine, Empty: null, Viewer: null, [], [Card(Id, "Kitchen") with { Truth = truth }], [], []));

        var code = await Verbs(api).Run(["projects"], Token);

        Assert.Equal((0, $"{Id}  planned  Kitchen  3 issues  2 PRs  2 agents  at-risk  -\n"), (code, _out.ToString().ReplaceLineEndings("\n")));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_show_lists_each_open_pr_with_its_state_since_and_who_it_waits_on()
    {
        var at = new DateTimeOffset(2026, 11, 12, 8, 0, 0, TimeSpan.Zero);
        var truth = new ProjectTruth([Pr(1, ProjectPrState.CiRed, at), Pr(2, ProjectPrState.Waiting, waitingOn: "joi"), Pr(3, ProjectPrState.Unknown)], OpenItems: 0, DoneItems: 0, TotalItems: 0, RunningAgents: 0, Health: null, BlockedOnYou: false);
        var api = new RoutedApi().On($"/sindri/projects/{Id}", HttpStatusCode.OK, Shown(Card(Id, "Kitchen") with { Truth = truth }, hidden: false));

        var code = await Verbs(api).Run(["project", "show", Id], Token);

        var text = _out.ToString().ReplaceLineEndings("\n");
        Assert.Equal(0, code);
        Assert.Contains("  PR acme/api#1  ciRed  2026-11-12T08:00:00Z  -  https://github.com/acme/api/pull/1\n", text, StringComparison.Ordinal);
        Assert.Contains("  PR acme/api#3  unknown  -  -  https://github.com/acme/api/pull/3\n", text, StringComparison.Ordinal);
        Assert.Contains("  PR acme/api#2  waiting  -  joi  https://github.com/acme/api/pull/2\n", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_projects_marks_a_project_blocked_on_you()
    {
        var truth = new ProjectTruth([Pr(1, ProjectPrState.CiRed, waitsOnYou: true)], OpenItems: 0, DoneItems: 0, TotalItems: 0, RunningAgents: 0, new ProjectTruthHealth(ProjectTruthLevel.OffTrack, "Off track: 1 of 1 PR red"), BlockedOnYou: true);
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, new ListProjectsResponse(_fine, Empty: null, Viewer: null, [], [Card(Id, "Kitchen") with { Truth = truth }], [], []));

        var code = await Verbs(api).Run(["projects"], Token);

        Assert.Equal((0, $"{Id}  planned  Kitchen  -  1 PR  off-track  blocked-on-you  -\n"), (code, _out.ToString().ReplaceLineEndings("\n")));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_projects_counts_only_non_draft_prs_and_uses_singular_PR_for_one()
    {
        var oneOpenAndDraft = new ProjectTruth([Pr(1, ProjectPrState.Ready), Pr(2, ProjectPrState.Draft)], OpenItems: 0, DoneItems: 0, TotalItems: 0, RunningAgents: 0, new ProjectTruthHealth(ProjectTruthLevel.OnTrack, "On track: 1 open PR, none red"), BlockedOnYou: false);
        var draftOnly = new ProjectTruth([Pr(3, ProjectPrState.Draft)], OpenItems: 0, DoneItems: 0, TotalItems: 0, RunningAgents: 0, Health: null, BlockedOnYou: false);
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, new ListProjectsResponse(_fine, Empty: null, Viewer: null, [],
        [
            Card(Id, "Kitchen") with { Truth = oneOpenAndDraft },
            Card("linear:project/a", "Drafts") with { Repos = ["acme/api"], OpenPrs = 1, Truth = draftOnly },
        ], [], []));

        var code = await Verbs(api).Run(["projects"], Token);

        Assert.Equal(
            (0, $"{Id}  planned  Kitchen  -  1 PR  on-track  -\nlinear:project/a  planned  Drafts  -  -\n"),
            (code, _out.ToString().ReplaceLineEndings("\n")));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_show_marks_the_pr_that_waits_on_you()
    {
        var truth = new ProjectTruth([Pr(1, ProjectPrState.CiRed, waitsOnYou: true), Pr(2, ProjectPrState.Waiting, waitingOn: "sam")], OpenItems: 0, DoneItems: 0, TotalItems: 0, RunningAgents: 0, Health: null, BlockedOnYou: true);
        var api = new RoutedApi().On($"/sindri/projects/{Id}", HttpStatusCode.OK, Shown(Card(Id, "Kitchen") with { Truth = truth }, hidden: false));

        var code = await Verbs(api).Run(["project", "show", Id], Token);

        var text = _out.ToString().ReplaceLineEndings("\n");
        Assert.Equal(0, code);
        Assert.Contains("  PR acme/api#1  ciRed  -  -  https://github.com/acme/api/pull/1  waits-on-you\n", text, StringComparison.Ordinal);
        Assert.Contains("  PR acme/api#2  waiting  -  sam  https://github.com/acme/api/pull/2\n", text, StringComparison.Ordinal);
    }

    private static ProjectTruthPr Pr(int number, ProjectPrState state, DateTimeOffset? since = null, string? waitingOn = null, bool waitsOnYou = false) =>
        new($"https://github.com/acme/api/pull/{number.ToString(CultureInfo.InvariantCulture)}", "acme/api", number, $"PR {number.ToString(CultureInfo.InvariantCulture)}", state, since, waitingOn, waitsOnYou);

    [Fact, Trait("Lane", "unit")]
    public void Usage_names_the_project_verbs() => Assert.All(_forms, form => Assert.Contains(form, Usage.Text, StringComparison.Ordinal));

    private static readonly AsOf _fine = new(7, 7, ProjectedAt: null, Rebuilding: false, Stalled: false);

    private static readonly string[] _sourceFlags = ["--branch <owner/name:branch>", "--branch-prefix <owner/name:prefix>", "--item <id>", "--clear-branches", "--clear-items"];
    private const string ItemA = "ITM-0123456789abcdef0123456789abcdef";

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_add_sends_typed_branches_prefixes_and_items_in_the_body()
    {
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, Accepted(Id, 1, "Kitchen", 9));

        var code = await Verbs(api).Run(["project", "add", "--name", "Kitchen", "--branch", "acme/api:feat/login", "--branch-prefix", "acme/api:feat/", "--item", ItemA], Token);

        Assert.Equal(0, code);
        Assert.Contains("\"branches\":[{\"repo\":\"acme/api\",\"name\":\"feat/login\",\"prefix\":false},{\"repo\":\"acme/api\",\"name\":\"feat/\",\"prefix\":true}]", api.Calls[^1].Body, StringComparison.Ordinal);
        Assert.Contains($"\"items\":[\"{ItemA}\"]", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_add_without_the_flags_sends_neither_list()
    {
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, Accepted(Id, 1, "Kitchen", 9));

        _ = await Verbs(api).Run(["project", "add", "--name", "Kitchen"], Token);

        Assert.DoesNotContain("\"branches\":[", api.Calls[^1].Body, StringComparison.Ordinal);   // a null list is "keep" (and none on attach); what matters is that no list is sent
        Assert.DoesNotContain("\"items\":[", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_edit_replaces_each_list_it_is_given_and_leaves_the_other_alone()
    {
        var api = new RoutedApi().On($"/sindri/projects/{Id}/change", HttpStatusCode.OK, Accepted(Id, 4, "Kitchen", 12));

        var code = await Verbs(api).Run(["project", "edit", Id, "--version", "3", "--branch", "acme/api:fix/x"], Token);

        Assert.Equal(0, code);
        Assert.Contains("\"branches\":[{\"repo\":\"acme/api\",\"name\":\"fix/x\",\"prefix\":false}]", api.Calls[^1].Body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"items\":[", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_edit_clear_flags_send_empty_lists()
    {
        var api = new RoutedApi().On($"/sindri/projects/{Id}/change", HttpStatusCode.OK, Accepted(Id, 4, "Kitchen", 12));

        var code = await Verbs(api).Run(["project", "edit", Id, "--version", "3", "--clear-branches", "--clear-items"], Token);

        Assert.Equal(0, code);
        Assert.Contains("\"branches\":[]", api.Calls[^1].Body, StringComparison.Ordinal);
        Assert.Contains("\"items\":[]", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("--branch", "feat/login")]
    [InlineData("--branch", "acme:feat/login")]
    [InlineData("--branch", "acme/api:")]
    [InlineData("--branch", ":feat/login")]
    [InlineData("--branch-prefix", "acme/api")]
    public async Task Cli_project_a_branch_that_is_not_repo_colon_name_is_a_usage_error(string flag, string value)
    {
        var api = new RoutedApi();

        var code = await Verbs(api).Run(["project", "add", "--name", "K", flag, value], Token);

        Assert.Equal(2, code);
        Assert.Contains("owner/name:branch", _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(api.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_clear_flags_are_edit_only_and_do_not_mix_with_their_list_flag()
    {
        var api = new RoutedApi();

        Assert.Equal(2, await Verbs(api).Run(["project", "add", "--name", "K", "--clear-items"], Token));
        Assert.Equal(2, await Verbs(api).Run(["project", "edit", Id, "--version", "1", "--item", ItemA, "--clear-items"], Token));
        Assert.Empty(api.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_branch_with_clear_branches_is_a_usage_error()
    {
        var api = new RoutedApi();

        var code = await Verbs(api).Run(["project", "edit", Id, "--version", "1", "--branch", "acme/api:feat/x", "--clear-branches"], Token);

        Assert.Equal(2, code);
        Assert.Contains("--clear-branches with --branch", _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(api.Calls);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("--branch")]
    [InlineData("--branch-prefix")]
    [InlineData("--item")]
    public async Task Cli_project_a_source_flag_as_the_last_argument_needs_a_value(string flag)
    {
        var api = new RoutedApi();

        var code = await Verbs(api).Run(["project", "add", "--name", "K", flag], Token);

        Assert.Equal(2, code);
        Assert.Contains(flag + " needs a value", _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(api.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_repeated_branch_and_item_flags_send_every_value_in_order()
    {
        var api = new RoutedApi().On("/sindri/projects", HttpStatusCode.OK, Accepted(Id, 1, "Kitchen", 9));

        var code = await Verbs(api).Run(["project", "add", "--name", "Kitchen", "--branch", "acme/api:a", "--branch", "acme/web:b", "--item", ItemA, "--item", "ITM-fedcba9876543210fedcba9876543210"], Token);

        Assert.Equal(0, code);
        Assert.Contains("\"branches\":[{\"repo\":\"acme/api\",\"name\":\"a\",\"prefix\":false},{\"repo\":\"acme/web\",\"name\":\"b\",\"prefix\":false}]", api.Calls[^1].Body, StringComparison.Ordinal);
        Assert.Contains($"\"items\":[\"{ItemA}\",\"ITM-fedcba9876543210fedcba9876543210\"]", api.Calls[^1].Body, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_edit_of_a_led_project_sends_its_typed_sources_and_prints_the_change()
    {
        const string Key = "linear:project/6f2a9c1e-7b34-4d58-9e0a-3c5d8b1f2a47";
        var api = new RoutedApi().On($"/sindri/projects/{Uri.EscapeDataString(Key)}/change", HttpStatusCode.OK, Accepted(Key, 1, Key, 12));

        var code = await Verbs(api).Run(["project", "edit", Key, "--version", "0", "--branch", "acme/api:feat/login", "--branch-prefix", "acme/api:fix/", "--clear-items"], Token);

        Assert.Equal(0, code);
        Assert.Contains("\"branches\":[{\"repo\":\"acme/api\",\"name\":\"feat/login\",\"prefix\":false},{\"repo\":\"acme/api\",\"name\":\"fix/\",\"prefix\":true}]", api.Calls[^1].Body, StringComparison.Ordinal);
        Assert.Contains("\"items\":[]", api.Calls[^1].Body, StringComparison.Ordinal);
        Assert.Contains(Key, _out.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_edit_of_a_led_project_with_a_link_shows_the_servers_refusal()
    {
        const string Key = "linear:project/6f2a9c1e-7b34-4d58-9e0a-3c5d8b1f2a47";
        var api = new RoutedApi().OnRaw($"/sindri/projects/{Uri.EscapeDataString(Key)}/change", HttpStatusCode.BadRequest, """{"type":"about:blank","title":"SND-PROJECT-004","status":400,"detail":"a project you lead takes notes, branches and work items here; edit everything else in Linear"}""");

        var code = await Verbs(api).Run(["project", "edit", Key, "--version", "0", "--link", "https://example.com/a"], Token);

        Assert.Equal(2, code);
        Assert.Contains("SND-PROJECT-004", _error.ToString(), StringComparison.Ordinal);
        Assert.Contains("edit everything else in Linear", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cli_project_show_prints_the_typed_sources()
    {
        var card = Card(Id, "Kitchen", version: 4) with
        {
            Branches = [new Core.Projects.Sources.BranchSource("acme/api", "feat/login", IsPrefix: false), new Core.Projects.Sources.BranchSource("acme/api", "feat/", IsPrefix: true)],
            Items = [ItemA],
        };
        var api = new RoutedApi().On($"/sindri/projects/{Id}", HttpStatusCode.OK, Shown(card, hidden: false));

        _ = await Verbs(api).Run(["project", "show", Id], Token);

        var text = _out.ToString().ReplaceLineEndings("\n");
        Assert.Contains("  branch: acme/api feat/login\n", text, StringComparison.Ordinal);
        Assert.Contains("  branch prefix: acme/api feat/\n", text, StringComparison.Ordinal);
        Assert.Contains($"  item: {ItemA}\n", text, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cli_project_show_of_a_led_project_prints_its_typed_sources(bool json)
    {
        const string Key = "linear:project/6f2a9c1e-7b34-4d58-9e0a-3c5d8b1f2a47";
        var card = Card(Key, "Checkout rewrite") with
        {
            Origin = ProjectOrigin.Led,
            Branches = [new Core.Projects.Sources.BranchSource("acme/api", "feat/login", IsPrefix: false), new Core.Projects.Sources.BranchSource("acme/api", "fix/", IsPrefix: true)],
            Items = [ItemA],
        };
        var api = new RoutedApi().On($"/sindri/projects/{Uri.EscapeDataString(Key)}", HttpStatusCode.OK, Shown(card, hidden: false));
        string[] expected = json
            ? ["\"origin\":\"led\"", "\"branches\":[{\"repo\":\"acme/api\",\"name\":\"feat/login\",\"prefix\":false},{\"repo\":\"acme/api\",\"name\":\"fix/\",\"prefix\":true}]", $"\"items\":[\"{ItemA}\"]"]
            : ["  branch: acme/api feat/login\n", "  branch prefix: acme/api fix/\n", $"  item: {ItemA}\n"];

        string[] args = json ? ["project", "show", Key, "--json"] : ["project", "show", Key];

        var code = await Verbs(api).Run(args, Token);

        var text = _out.ToString().ReplaceLineEndings("\n");
        Assert.Equal(0, code);
        Assert.All(expected, part => Assert.Contains(part, text, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void Usage_names_the_typed_source_flags() =>
        Assert.All(_sourceFlags, flag => Assert.Contains(flag, Usage.Text, StringComparison.Ordinal));

    private static ProjectCard Card(string key, string name, ProjectState? state = ProjectState.Planned, int? issues = null, bool counting = false, DateTimeOffset? at = null, long version = 1, string? notes = null, IReadOnlyList<ProjectLink>? links = null) =>
        new(key, ProjectOrigin.HandMade, name, Description: null, state, StateSetByOwner: false, Health: null, Lead: null, Target: null, issues, counting, OpenPrs: null, PrScope: null, at, FinishedAt: null, [], links ?? [], notes, Synced: true, version);

    private static GetProjectResponse Shown(ProjectCard card, bool hidden) => new(_fine, Viewer: null, [], card, hidden, Updates: []);

    private ProjectVerbs Verbs(RoutedApi api, DateOnly? today = null)
    {
        var client = new ControlPlaneClient(_probe, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), Human, _ => ValueTask.FromResult((RepoName?)null)), handler: api);
        return new ProjectVerbs(client, new Output(_out, _error, SliceHarness.Json), (_, _) => Task.FromResult<Kernel.Error?>(null), today is { } day ? () => day : null);
    }
}
