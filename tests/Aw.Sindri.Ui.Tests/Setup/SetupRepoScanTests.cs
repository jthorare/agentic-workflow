using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Setup;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Setup;

namespace Aw.Sindri.Ui.Tests.Setup;

/// <summary>First-run repo scan on <see cref="SetupRepoFormViewModel"/> (#3049, first-run spec §4.3): streamed rows, known pre-ticking, stop/retry/other folder, drag-and-drop fallback, and multi-repo add.</summary>
[Lane(TestLane.Unit)]
public sealed class SetupRepoScanTests
{
    private readonly SetupFixture _f = new("extra-setup-ready");

    // The job every AddRepo "started" answer names.
    private const string AddJob = "JOB-00000000000000000000000000000006";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<(SetupViewModel Setup, SetupRepoFormViewModel Form, SetupStepViewModel Step)> Open(SetupFixture? f = null)
    {
        f ??= _f;
        f.Serve("first-run");
        var setup = await f.Read(Token);
        var step = setup.Steps.Single(s => string.Equals(s.Id, "repo", StringComparison.Ordinal));
        return (setup, step.Repo!, step); // why: the repo step attaches SetupRepoFormViewModel
    }

    [Fact]
    public async Task First_run_scans_home_pre_ticks_known_repos_and_keeps_already_added_unticked()
    {
        _f.Server.ScanReposRows =
        [
            new RepoScanRowView("/work/app", "github.com", "acme/app", Known: true, InProfile: false, Worktrees: 3),
            new RepoScanRowView("/work/web", "github.com", "acme/web", Known: false, InProfile: false, Worktrees: 0),
            new RepoScanRowView("/work/old", Host: null, Slug: null, Known: true, InProfile: true, Worktrees: 0),
        ];
        _f.Server.ScanReposEnd = new RepoScanEndView(Done: true, Folders: 18, Repos: 3, KnownFailed: false);

        var (_, form, _) = await Open();

        Assert.Equal(3, form.ScannedRepos.Count);
        Assert.Equal([true, false, false], form.ScannedRepos.Select(static r => r.IsTicked));
        Assert.Equal([true, true, false], form.ScannedRepos.Select(static r => r.CanTick));
        Assert.Equal((1, true, "Add 1 repo"), (form.TickedCount, form.CanAdd, form.AddText));
        Assert.Equal("worktrees: 3", form.ScannedRepos[0].WorktreesText);
        Assert.Equal(Labels.SetupScanNoRemote, form.ScannedRepos[2].Subtitle);
        Assert.Equal("3 repos under ~, 3 levels deep (18 folders)", form.ScanStatusText);
    }

    [Fact]
    public async Task Stopping_a_running_scan_keeps_rows_found_so_far_and_cancels_the_rest()
    {
        var stream = CancellationToken.None;
        var secondGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.ScanReposRows =
        [
            new RepoScanRowView("/work/app", "github.com", "acme/app", Known: true, InProfile: false, Worktrees: 0),
            new RepoScanRowView("/work/web", "github.com", "acme/web", Known: false, InProfile: false, Worktrees: 0),
        ];
        _f.Server.BeforeScanRow = async (index, ct) =>
        {
            if (index == 1)
            {
                stream = ct;
                _ = firstSeen.TrySetResult();
                await secondGate.Task.WaitAsync(ct);
            }
        };

        var (_, form, _) = await Open();
        await firstSeen.Task.WaitAsync(Token);
        var scanning = form.IsScanning;
        form.StopScan();

        Assert.True(scanning);
        Assert.True(stream.IsCancellationRequested);
        Assert.False(form.IsScanning);
        _ = Assert.Single(form.ScannedRepos);
        Assert.Equal("/work/app", form.ScannedRepos[0].Path);
        Assert.Contains("stopped", form.ScanStatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Ticking_updates_the_selection_count_and_primary_button_words()
    {
        _f.Server.ScanReposRows =
        [
            new RepoScanRowView("/work/app", "github.com", "acme/app", Known: false, InProfile: false, Worktrees: 0),
            new RepoScanRowView("/work/web", "github.com", "acme/web", Known: false, InProfile: false, Worktrees: 0),
        ];

        var (_, form, _) = await Open();
        Assert.Equal((0, false, "Add a repo"), (form.TickedCount, form.CanAdd, form.AddText));

        form.ScannedRepos[0].IsTicked = true;
        Assert.Equal((1, true, "Add 1 repo"), (form.TickedCount, form.CanAdd, form.AddText));

        form.ScannedRepos[1].IsTicked = true;
        Assert.Equal((2, true, "Add 2 repos"), (form.TickedCount, form.CanAdd, form.AddText));
    }

    [Fact]
    public async Task Dropping_folders_adds_ticked_rows_and_re_ticks_an_existing_one_without_duplicating()
    {
        _f.Server.ScanReposRows = [new RepoScanRowView("/work/app", "github.com", "acme/app", Known: false, InProfile: false, Worktrees: 0)];
        var (_, form, _) = await Open();

        form.DropFolders(["/work/app/", "/work/dropped", "/work/dropped"]);

        Assert.Equal(["/work/app", "/work/dropped"], form.ScannedRepos.Select(static r => r.Path), StringComparer.Ordinal);
        Assert.All(form.ScannedRepos, r => Assert.True(r.IsTicked));
        Assert.Equal((2, "Add 2 repos"), (form.TickedCount, form.AddText));
    }

    [Fact]
    public async Task Confirm_adds_all_ticked_repos_and_keeps_a_failed_row_with_its_error()
    {
        _f.Server.ScanReposRows =
        [
            new RepoScanRowView("/work/app", "github.com", "acme/app", Known: true, InProfile: false, Worktrees: 0),
            new RepoScanRowView("/work/bad", "github.com", "acme/bad", Known: true, InProfile: false, Worktrees: 0),
        ];
        _f.Server.AddRepoAnswerFor = req => string.Equals(req.Path, "/work/bad", StringComparison.Ordinal)
            ? RouteAnswer.Problem("setup-repos", "not-a-checkout")
            : RouteAnswer.SpecShaped("setup-repos", "started");

        _f.Server.JobAnswers[AddJob] = RouteAnswer.Api("jobs-id", "succeeded");

        var (_, form, step) = await Open();
        await form.Add(Token);

        Assert.Equal([new AddRepoRequest("/work/app"), new AddRepoRequest("/work/bad")], _f.Server.AddedRepos);
        Assert.Equal((true, false, false), (form.ScannedRepos[0].InProfile, form.ScannedRepos[0].IsTicked, form.ScannedRepos[0].HasError));
        Assert.Equal((false, true, Labels.SetupErr001), (form.ScannedRepos[1].InProfile, form.ScannedRepos[1].IsTicked, form.ScannedRepos[1].ErrorText));
        Assert.Equal("Working", step.ChipWord);
    }

    [Fact]
    public async Task Look_in_another_folder_restarts_the_scan_from_the_chosen_folder()
    {
        var (_, form, _) = await Open();
        _f.Folders.Queue("/home/dev/projects");
        _f.Server.ScanReposRows = [new RepoScanRowView("/home/dev/projects/api", "github.com", "acme/api", Known: true, InProfile: false, Worktrees: 0)];

        await form.LookInAnotherFolder(Token);

        Assert.Equal("/home/dev/projects", form.ScanRoot);
        Assert.Equal((string?)"/home/dev/projects", _f.Server.ScanCalls[^1].Root);
        _ = Assert.Single(form.ScannedRepos);
    }

    [Fact]
    public async Task Scan_refusal_shows_plain_words_and_retry_scans_again()
    {
        _f.Server.ScanReposError = RouteAnswer.Problem(HttpStatusCode.BadRequest, "SND-SETUP-008", "outside home");
        var (_, form, _) = await Open();

        Assert.Equal((true, Labels.SetupScanBadRoot), (form.HasScanError, form.ScanErrorText));
        Assert.DoesNotContain("SND-", form.ScanErrorText, StringComparison.Ordinal);

        _f.Server.ScanReposError = null;
        _f.Server.ScanReposRows = [new RepoScanRowView("/work/app", "github.com", "acme/app", Known: true, InProfile: false, Worktrees: 0)];
        await form.RetryScan(Token);

        Assert.Equal((false, 1), (form.HasScanError, form.ScannedRepos.Count));
    }

    [Fact]
    public async Task Known_failed_sets_notice_and_ticks_nothing()
    {
        _f.Server.ScanReposRows = [new RepoScanRowView("/work/app", "github.com", "acme/app", Known: false, InProfile: false, Worktrees: 0)];
        _f.Server.ScanReposEnd = new RepoScanEndView(Done: true, Folders: 4, Repos: 1, KnownFailed: true);

        var (_, form, _) = await Open();

        Assert.Equal((true, 0), (form.HasKnownFailed, form.TickedCount));
    }

    [Fact]
    public async Task A_done_repo_step_does_not_auto_scan_until_asked()
    {
        _f.Server.ScanReposRows = [new RepoScanRowView("/work/app", "github.com", "acme/app", Known: true, InProfile: false, Worktrees: 0)];
        _f.Serve("all-done");

        var form = (await _f.Read(Token)).Steps.Single(s => string.Equals(s.Id, "repo", StringComparison.Ordinal)).Repo!; // why: the repo step attaches SetupRepoFormViewModel

        Assert.Empty(_f.Server.ScanCalls);
        Assert.Empty(form.ScannedRepos);
    }
}
