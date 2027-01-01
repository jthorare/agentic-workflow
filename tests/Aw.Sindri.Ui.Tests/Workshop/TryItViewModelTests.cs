using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Workshop;
using Aw.Sindri.Ui.Api.Worktrees;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>"Try it" against a fake Sindri (issue 7050): when it asks, when it starts, what it shows while it runs and when it ends.</summary>
[Lane(TestLane.Unit)]
public sealed class TryItViewModelTests
{
    private const string Tree = "/work/wt";
    private const string Page = "http://127.0.0.1:5173/";

    private readonly FakeSindriApi _api = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly List<string> _shown = [];
    private readonly List<WorkshopPageTarget> _targets = [];
    private int _closed;
    private int _back;

    private static WorkshopStepView Server(params string[] run) => new("web", "server", run, Dir: null, Ready: "/", Settings: null, Open: true);

    private static WorkshopRunView Run(string state, string? url = null, params string[] lines) =>
        new("r1", "demo-app", Tree, state, Ended(state) ? "web ended with 1" : null, url, A.Noon, EndedAt: null,
            [new WorkshopRunStepView("web", "server", state switch { "ready" => "ready", "failed" => "failed", "stopped-by-a-crash" => "failed", _ => "running" }, 5173, ExitCode: null, lines)]);

    private static bool Ended(string state) => string.Equals(state, "failed", StringComparison.Ordinal) || string.Equals(state, "stopped-by-a-crash", StringComparison.Ordinal);

    private TryItViewModel Trying()
    {
        _api.SeedWorktrees(new WorktreeView("wt_1", Tree, "demo-app", "b", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: false, "human"));
        return new TryItViewModel(_api, static () => new Uri("http://127.0.0.1:7410/"), _clock)
        {
            ShowPage = target =>
            {
                _targets.Add(target);
                _shown.Add(target.Url);
            },
            ClosePage = () => _closed++,
            BackToCard = () => _back++,
        };
    }

    private void Workshop(bool approved, IReadOnlyList<WorkshopStepView>? previous = null, string? doubt = null) =>
        _api.Workshop = new WorkshopView("demo-app", Tree, "h1", approved, Approval: null, doubt is null ? null : "abc", doubt, [Server("npm", "run", "dev")], [], previous);

    private static TryTarget Card(params string[] worktrees) => new("c1", "Fix the list", worktrees.Length > 0 ? worktrees : ["wt_1"]);

    [Fact]
    public async Task Unapproved_steps_are_shown_and_nothing_starts()
    {
        var trying = Trying();
        Workshop(approved: false);

        await trying.Open(Card());

        Assert.Equal((TryStage.Ask, "Start this app?"), (trying.Stage, trying.Heading));
        Assert.Equal("npm run dev · ready at / · its page opens", Assert.Single(trying.Steps).Text);
        Assert.DoesNotContain(_api.WorkshopCallLog, static c => c.StartsWith("start", StringComparison.Ordinal) || c.StartsWith("approve", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Approve_sends_the_hash_that_was_shown_starts_and_opens_the_page()
    {
        var trying = Trying();
        Workshop(approved: false);
        _api.WorkshopRun = Run("ready", Page);
        _api.WorkshopApproval = new WorkshopApprovalView("demo-app", "/work", "h1", A.Noon, "human", Worktree: null, Commit: null);
        await trying.Open(Card());

        var going = trying.Approve();

        Assert.Equal((TryStage.Live, Page), (trying.Stage, Assert.Single(_shown)));
        Assert.Contains(_api.WorkshopCallLog, static c => string.Equals(c, "approve h1", StringComparison.Ordinal));
        trying.Leave();
        await going;
    }

    [Fact]
    public async Task Approved_steps_start_at_once()
    {
        var trying = Trying();
        Workshop(approved: true);
        _api.WorkshopRun = Run("starting", url: null, "compiling");

        var going = trying.Open(Card());

        Assert.Equal((TryStage.Starting, "compiling"), (trying.Stage, trying.Lines));
        Assert.Equal("Starting · port 5173", Assert.Single(trying.Steps).Text);
        Assert.Empty(_shown);
        _api.WorkshopRun = Run("ready", Page);
        _clock.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(TryStage.Live, trying.Stage);
        trying.Leave();
        await going;
    }

    [Fact]
    public async Task A_run_that_goes_on_already_is_taken_up_without_a_second_start()
    {
        var trying = Trying();
        _api.WorkshopRuns = [Run("ready", Page)];

        var going = trying.Open(Card());

        Assert.Equal(TryStage.Live, trying.Stage);
        Assert.DoesNotContain(_api.WorkshopCallLog, static c => c.StartsWith("start", StringComparison.Ordinal));
        trying.Leave();
        await going;
    }

    [Fact]
    public async Task A_crash_closes_the_page_says_the_last_lines_and_offers_to_start_again()
    {
        var trying = Trying();
        _api.WorkshopRuns = [Run("ready", Page)];
        var going = trying.Open(Card());
        var closed = _closed;

        _api.WorkshopRun = Run("stopped-by-a-crash", url: null, "panic: port gone");
        _clock.Advance(TimeSpan.FromSeconds(2));
        await going;

        Assert.Equal((TryStage.Crashed, "panic: port gone", "web ended with 1"), (trying.Stage, trying.Lines, trying.Text));
        Assert.True(trying.CanStartAgain);
        Assert.Equal(closed + 1, _closed);
    }

    [Fact]
    public async Task Stop_ends_the_run_and_closes_the_page()
    {
        var trying = Trying();
        _api.WorkshopRuns = [Run("ready", Page)];
        var going = trying.Open(Card());
        _api.WorkshopRun = Run("stopped");

        await trying.Stop();

        Assert.Equal(TryStage.Stopped, trying.Stage);
        Assert.Contains(_api.WorkshopCallLog, static c => string.Equals(c, "stop r1", StringComparison.Ordinal));
        _clock.Advance(TimeSpan.FromSeconds(2));
        await going;
    }

    [Fact]
    public async Task Cancel_before_the_start_answers_stops_what_it_started()
    {
        var trying = Trying();
        Workshop(approved: true);
        _api.WorkshopRun = Run("starting");
        _api.StartWorkshopGate = new TaskCompletionSource();
        var going = trying.Open(Card());

        await trying.Stop();
        _api.WorkshopRun = Run("stopped");
        _api.StartWorkshopGate.SetResult();
        await going;

        Assert.Equal(TryStage.Stopped, trying.Stage);
        Assert.Contains(_api.WorkshopCallLog, static c => string.Equals(c, "stop r1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Changed_steps_ask_again_and_say_what_changed()
    {
        var trying = Trying();
        Workshop(approved: false, previous: [Server("npm", "start"), new WorkshopStepView("db", "command", ["make", "db"], Dir: null, Ready: null, Settings: null, Open: false)]);

        await trying.Open(Card());

        Assert.Equal("The start steps changed", trying.Heading);
        Assert.Equal(["Changed: web. It was: npm start · ready at / · its page opens", "Gone: db."], trying.Changes);
    }

    [Fact]
    public async Task Process_compose_env_and_depends_on_are_shown_and_diffed()
    {
        var trying = Trying();
        var before = new WorkshopStepView("web", "server", ["npm", "run", "dev"], Dir: null, Ready: "/", Settings: null, Open: true, Env: new Dictionary<string, string>(StringComparer.Ordinal) { ["MODE"] = "dev" }, DependsOn: ["api"]);
        var now = before with { Env = new Dictionary<string, string>(StringComparer.Ordinal) { ["MODE"] = "staging" } };
        _api.Workshop = new WorkshopView("demo-app", Tree, "h2", Approved: false, Approval: null, Commit: null, Doubt: null, [now], [], [before]);

        await trying.Open(Card());

        Assert.Equal("The start steps changed", trying.Heading);
        Assert.Contains("env MODE=staging", Assert.Single(trying.Steps).Text, StringComparison.Ordinal);
        Assert.Contains("after api", Assert.Single(trying.Steps).Text, StringComparison.Ordinal);
        Assert.Contains("MODE=dev", Assert.Single(trying.Changes), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_doubt_about_the_commits_is_said()
    {
        var trying = Trying();
        Workshop(approved: false, doubt: "the commits come from a fork");

        await trying.Open(Card());

        Assert.StartsWith("Look closer: the commits come from a fork.", trying.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Steps_that_change_while_they_are_read_are_read_again()
    {
        var trying = Trying();
        Workshop(approved: false);
        await trying.Open(Card());
        _api.WorkshopApproval = new Error("SND-WORKSHOP-003", ErrorKind.Conflict, "changed");

        await trying.Approve();

        Assert.Equal(TryStage.Ask, trying.Stage);
        Assert.Equal("The steps changed while you read them. Read them again.", trying.Note);
    }

    [Fact]
    public async Task A_repo_without_the_file_says_so_and_looks_again()
    {
        var trying = Trying();
        _api.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file");
        await trying.Open(Card());
        Assert.Equal((TryStage.NoFile, true), (trying.Stage, trying.CanLookAgain));

        Workshop(approved: false);
        await trying.StartAgain();

        Assert.Equal(TryStage.Ask, trying.Stage);
    }

    [Fact]
    public async Task A_run_that_cannot_be_ended_offers_to_stop_again()
    {
        var trying = Trying();
        _api.WorkshopRuns = [Run("still-running")];

        var going = trying.Open(Card());

        Assert.Equal((TryStage.Stuck, true, false), (trying.Stage, trying.CanStopAgain, trying.CanStartAgain));
        trying.Leave();
        await going;
    }

    [Fact]
    public async Task A_card_without_a_known_worktree_says_so()
    {
        var trying = Trying();

        await trying.Open(Card("wt_other"));

        Assert.Equal((TryStage.Error, "This card has no worktree that Sindri knows."), (trying.Stage, trying.Text));
    }

    [Fact]
    public async Task A_card_started_with_an_untracked_session_worktree_refreshes_the_repo_and_opens()
    {
        var trying = Trying();
        Workshop(approved: false);
        _api.FreshWorktrees =
        [
            new WorktreeView(WorktreeId: null, Tree, "demo-app", "sindri/open/launch/work", string.Empty, Reclaimable: false, Tracked: false, Dirty: false, Merged: false, Missing: false, string.Empty, Session: "claude-code/s1"),
        ];

        await trying.Open(new TryTarget("c1", "Fix the list", [], ["claude-code/s1"], "demo-app"));

        Assert.Equal(TryStage.Ask, trying.Stage);
        Assert.Contains("read demo-app", _api.WorktreeCallLog, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_bare_session_id_matches_a_provider_prefixed_worktree_and_skips_missing_tracked_worktrees()
    {
        var trying = Trying();
        Workshop(approved: false);
        _api.SeedWorktrees(
            new WorktreeView("wt_gone", "/work/gone", "demo-app", "old", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: true, "human"),
            new WorktreeView(WorktreeId: null, Tree, "demo-app", "sindri/open/launch/work", string.Empty, Reclaimable: false, Tracked: false, Dirty: false, Merged: false, Missing: false, string.Empty, Session: "claude-code/s1"));

        await trying.Open(new TryTarget("c1", "Fix the list", ["wt_gone"], ["s1"], "demo-app"));

        Assert.Equal(TryStage.Ask, trying.Stage);
    }

    [Fact]
    public async Task Back_leaves_the_app_running_and_stops_looking()
    {
        var trying = Trying();
        _api.WorkshopRuns = [Run("ready", Page)];
        var going = trying.Open(Card());

        trying.Back();
        await going;

        Assert.Equal((TryStage.None, 1), (trying.Stage, _back));
        Assert.DoesNotContain(_api.WorkshopCallLog, static c => string.Equals(c, "stop r1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ready_run_with_front_door_bootstraps_and_opens_front_door_instead_of_direct_url()
    {
        const string frontDoor = "http://localhost:4101";
        const string bootstrap = "http://localhost:4101/_sindri/bootstrap?token=secret123";
        var trying = Trying();
        _api.WorkshopRuns = [Run("ready", Page) with { FrontDoorUrl = frontDoor }];
        _api.WorkshopBootstrap = new WorkshopBootstrapView("r1", frontDoor, bootstrap);

        var going = trying.Open(Card());

        Assert.Equal(TryStage.Live, trying.Stage);
        Assert.Contains("bootstrap r1", _api.WorkshopCallLog, StringComparer.Ordinal);
        Assert.Equal(new WorkshopPageTarget(frontDoor, bootstrap), Assert.Single(_targets));
        trying.Leave();
        await going;
    }

    [Fact]
    public async Task Ready_run_with_front_door_falls_back_to_direct_url_when_older_sindri_lacks_bootstrap_route()
    {
        const string frontDoor = "http://localhost:4101";
        var trying = Trying();
        _api.WorkshopRuns = [Run("ready", Page) with { FrontDoorUrl = frontDoor }];
        _api.WorkshopBootstrap = SindriUiErrors.BadStatus.With(SindriErrorReading.BadStatusMessage("/sindri/workshop/runs/r1/bootstrap", HttpStatusCode.NotFound));

        var going = trying.Open(Card());

        Assert.Equal(TryStage.Live, trying.Stage);
        Assert.Equal(new WorkshopPageTarget(Page), Assert.Single(_targets));
        trying.Leave();
        await going;
    }

    [Fact]
    public async Task Ready_run_with_front_door_retries_on_transient_bootstrap_error_instead_of_bypassing_proxy()
    {
        const string frontDoor = "http://localhost:4101";
        const string bootstrap = "http://localhost:4101/_sindri/bootstrap?token=secret123";
        var trying = Trying();
        var ready = Run("ready", Page) with { FrontDoorUrl = frontDoor };
        _api.WorkshopRuns = [ready];
        _api.WorkshopRun = ready;
        _api.WorkshopBootstrap = SindriUiErrors.Unreachable.With("temporarily busy");

        var going = trying.Open(Card());

        Assert.NotEqual(TryStage.Live, trying.Stage);
        Assert.Empty(_targets);
        Assert.Contains("temporarily busy", trying.Note, StringComparison.Ordinal);

        _api.WorkshopBootstrap = new WorkshopBootstrapView("r1", frontDoor, bootstrap);
        _clock.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(TryStage.Live, trying.Stage);
        Assert.Equal(new WorkshopPageTarget(frontDoor, bootstrap), Assert.Single(_targets));
        trying.Leave();
        await going;
    }

    [Fact]
    public async Task Stop_during_in_flight_bootstrap_does_not_revert_stopped_run_to_live()
    {
        const string frontDoor = "http://localhost:4101";
        const string bootstrap = "http://localhost:4101/_sindri/bootstrap?token=secret123";
        var trying = Trying();
        Workshop(approved: true);
        _api.WorkshopRun = Run("starting");
        var going = trying.Open(Card());

        _api.BootstrapWorkshopGate = new TaskCompletionSource();
        _api.WorkshopBootstrap = new WorkshopBootstrapView("r1", frontDoor, bootstrap);
        _api.WorkshopRun = Run("ready", Page) with { FrontDoorUrl = frontDoor };
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        _api.WorkshopRun = Run("stopped");
        await trying.Stop();
        Assert.Equal(TryStage.Stopped, trying.Stage);

        _api.BootstrapWorkshopGate.SetResult();
        await going;

        Assert.Equal(TryStage.Stopped, trying.Stage);
        Assert.Empty(_targets);
    }

    [Fact]
    public async Task Ready_run_without_open_url_does_not_open_front_door()
    {
        var trying = Trying();
        _api.WorkshopRuns = [Run("ready", url: null) with { FrontDoorUrl = "http://localhost:4101" }];

        var going = trying.Open(Card());

        Assert.Equal(TryStage.Starting, trying.Stage);
        Assert.Empty(_targets);
        Assert.DoesNotContain(_api.WorkshopCallLog, static c => c.StartsWith("bootstrap", StringComparison.Ordinal));
        trying.Leave();
        await going;
    }

    [Fact]
    public async Task Ready_run_with_permanent_bootstrap_error_transitions_to_error()
    {
        var trying = Trying();
        _api.WorkshopRuns = [Run("ready", Page) with { FrontDoorUrl = "http://localhost:4101" }];
        _api.WorkshopBootstrap = new Error("SND-AUTH-002", ErrorKind.Forbidden, "Only the owner may do this");

        await trying.Open(Card());

        Assert.Equal((TryStage.Error, "Only the owner may do this"), (trying.Stage, trying.Text));
        Assert.Empty(_targets);
    }

    private async Task<TryItViewModel> NoFile()
    {
        var trying = Trying();
        _api.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file");
        await trying.Open(Card());
        return trying;
    }

    private static WorkshopDraftView Draft(string hash) =>
        new("demo-app", Tree, hash, Exists: false, ["package.json"], ["Check that 'web' reads PORT."], [Server("npm", "run", "dev")]);

    private bool Called(string call) => _api.WorkshopCallLog.Any(c => c.StartsWith(call, StringComparison.Ordinal));

    [Fact]
    public async Task A_draft_shows_its_steps_and_writes_nothing()
    {
        var trying = await NoFile();
        _api.WorkshopDraft = Draft("d1");

        await trying.DraftFile();

        Assert.Equal((TryStage.Draft, "Read from package.json. Nothing is written yet."), (trying.Stage, trying.Text));
        Assert.Equal("npm run dev · ready at / · its page opens", Assert.Single(trying.Steps).Text);
        Assert.Equal("Check that 'web' reads PORT.", Assert.Single(trying.Changes));
        Assert.False(Called("write"));
    }

    [Fact]
    public async Task Save_writes_the_draft_that_was_read_and_starts_nothing()
    {
        var trying = await NoFile();
        _api.WorkshopDraft = Draft("d1");
        await trying.DraftFile();
        _api.WrittenWorkshopDraft = new WrittenWorkshopDraftView("demo-app", Tree + "/.agentic-workflow/workshop.json", "d1");
        Workshop(approved: true);

        await trying.SaveDraft();

        Assert.True(Called("write d1"));
        Assert.Equal((TryStage.Ask, "Saved. Nothing has run."), (trying.Stage, trying.Note));
        Assert.False(Called("start"));
    }

    [Fact]
    public async Task A_draft_that_changed_is_shown_again_before_it_can_be_saved()
    {
        var trying = await NoFile();
        _api.WorkshopDraft = Draft("d1");
        await trying.DraftFile();
        _api.WorkshopDraft = Draft("d2");
        _api.WrittenWorkshopDraft = new Error("SND-WORKSHOP-003", ErrorKind.Conflict, "changed");

        await trying.SaveDraft();

        Assert.Equal((TryStage.Draft, "The repo's files changed, so the draft changed. Read it again."), (trying.Stage, trying.Note));
        Assert.False(trying.IsBusy);
    }

    [Fact]
    public async Task A_repo_with_nothing_to_draft_from_says_so()
    {
        var trying = await NoFile();
        _api.WorkshopDraft = new Error("SND-WORKSHOP-009", ErrorKind.NotFound, "nothing");

        await trying.DraftFile();

        Assert.Equal((TryStage.NoFile, "Nothing in this repo says how its app starts, so there is no draft."), (trying.Stage, trying.Note));
        Assert.False(trying.IsBusy);
    }

    [Fact]
    public async Task Save_takes_the_draft_buttons_away_while_the_runs_are_read()
    {
        var trying = await NoFile();
        _api.WorkshopDraft = Draft("d1");
        await trying.DraftFile();
        _api.WrittenWorkshopDraft = new WrittenWorkshopDraftView("demo-app", Tree + "/.agentic-workflow/workshop.json", "d1");
        Workshop(approved: true);
        _api.ListWorkshopRunsGate = new TaskCompletionSource();

        var saving = trying.SaveDraft();
        Assert.Equal(TryStage.Reading, trying.Stage);
        Assert.False(trying.CanSaveDraft);
        Assert.False(trying.IsBusy);

        await trying.SaveDraft();
        trying.DropDraft();
        Assert.Equal(TryStage.Reading, trying.Stage);
        Assert.Equal(1, _api.WorkshopCallLog.Count(static c => c.StartsWith("write", StringComparison.Ordinal)));

        _api.ListWorkshopRunsGate.SetResult();
        await saving;

        Assert.Equal((TryStage.Ask, "Saved. Nothing has run."), (trying.Stage, trying.Note));
    }

    [Fact]
    public async Task A_failed_reread_after_a_changed_draft_keeps_its_own_message()
    {
        var trying = await NoFile();
        _api.WorkshopDraft = Draft("d1");
        await trying.DraftFile();
        _api.WorkshopDraft = new Error("SND-WORKSHOP-002", ErrorKind.Unavailable, "The repo could not be read.");
        _api.WrittenWorkshopDraft = new Error("SND-WORKSHOP-003", ErrorKind.Conflict, "changed");

        await trying.SaveDraft();

        Assert.Equal("The repo could not be read.", trying.Note);
        Assert.False(trying.IsBusy);
    }

    [Fact]
    public async Task Dont_save_goes_back_and_writes_nothing()
    {
        var trying = await NoFile();
        _api.WorkshopDraft = Draft("d1");
        await trying.DraftFile();

        trying.DropDraft();

        Assert.Equal(TryStage.NoFile, trying.Stage);
        Assert.Empty(trying.Steps);
        Assert.False(Called("write"));
    }

    [Fact]
    public async Task Leaving_during_the_draft_read_shows_no_draft()
    {
        var trying = await NoFile();
        _api.WorkshopDraft = Draft("d1");
        _api.WorkshopDraftGate = new TaskCompletionSource();

        var drafting = trying.DraftFile();
        trying.Back();
        _api.WorkshopDraftGate.SetResult();
        await drafting;

        Assert.Equal((TryStage.None, 1), (trying.Stage, _back));
        Assert.False(Called("write"));
    }

    [Fact]
    public async Task Leaving_during_the_write_shows_no_saved_note()
    {
        var trying = await NoFile();
        _api.WorkshopDraft = Draft("d1");
        await trying.DraftFile();
        _api.WrittenWorkshopDraft = new WrittenWorkshopDraftView("demo-app", Tree + "/.agentic-workflow/workshop.json", "d1");
        _api.WrittenWorkshopDraftGate = new TaskCompletionSource();
        Workshop(approved: true);

        var saving = trying.SaveDraft();
        trying.Leave();
        _api.WrittenWorkshopDraftGate.SetResult();
        await saving;

        Assert.Equal(TryStage.None, trying.Stage);
        Assert.DoesNotContain("Saved", trying.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_appeared_meanwhile_is_read_as_saved_and_asks_for_the_approval()
    {
        var trying = await NoFile();
        _api.WorkshopDraft = Draft("d1");
        await trying.DraftFile();
        _api.WrittenWorkshopDraft = new Error("SND-WORKSHOP-010", ErrorKind.Conflict, "A workshop file is already there.");
        Workshop(approved: false);

        await trying.SaveDraft();

        Assert.Equal((TryStage.Ask, "A workshop file is already there."), (trying.Stage, trying.Note));
        Assert.False(trying.IsBusy);
    }

    [Fact]
    public async Task Another_write_error_keeps_the_draft_and_its_buttons()
    {
        var trying = await NoFile();
        _api.WorkshopDraft = Draft("d1");
        await trying.DraftFile();
        _api.WrittenWorkshopDraft = new Error("SND-WORKSHOP-004", ErrorKind.Unavailable, "The file could not be written.");

        await trying.SaveDraft();

        Assert.Equal((TryStage.Draft, "The file could not be written."), (trying.Stage, trying.Note));
        Assert.False(trying.IsBusy);
        Assert.True(trying.CanSaveDraft);
    }

    [Fact]
    public async Task A_draft_for_a_repo_that_already_has_a_file_shows_no_draft()
    {
        var trying = await NoFile();
        Workshop(approved: false);
        _api.WorkshopDraft = new WorkshopDraftView("demo-app", Tree, "d1", Exists: true, ["package.json"], [], [Server("npm", "run", "dev")]);

        await trying.DraftFile();

        Assert.NotEqual(TryStage.Draft, trying.Stage);
        Assert.False(trying.CanSaveDraft);
        Assert.False(trying.IsBusy);
        Assert.False(Called("write"));
    }
}
