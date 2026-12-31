using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Setup;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Setup;

namespace Aw.Sindri.Ui.Tests.Setup;

/// <summary>How a repo scan ends and how ticked repos are added (#3049): stopped, cut off, one job at a time, and a typed folder beside ticked rows.</summary>
[Lane(TestLane.Unit)]
public sealed class SetupRepoScanEndingTests
{
    // The job every AddRepo "started" answer names.
    private const string AddJob = "JOB-00000000000000000000000000000006";

    private static readonly RepoScanRowView _app = new("/work/app", "github.com", "acme/app", Known: true, InProfile: false, Worktrees: 0);
    private static readonly RepoScanRowView _web = new("/work/web", "github.com", "acme/web", Known: true, InProfile: false, Worktrees: 0);

    private readonly SetupFixture _f = new("extra-setup-ready");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<SetupRepoFormViewModel> Open()
    {
        _f.Serve("first-run");
        var setup = await _f.Read(Token);
        return setup.Steps.Single(s => string.Equals(s.Id, "repo", StringComparison.Ordinal)).Repo!; // why: the repo step attaches SetupRepoFormViewModel
    }

    [Fact]
    public async Task Rows_that_arrive_after_Stop_are_dropped()
    {
        var gate = new TaskCompletionSource();
        _f.Server.ScanReposRows = [_app, _web];
        _f.Server.ScanReposIgnoresCancel = true;
        _f.Server.BeforeScanRow = (index, _) => index == 1 ? gate.Task : Task.CompletedTask;
        var form = await Open();

        form.StopScan();
        gate.SetResult();
        for (var i = 0; i < 20; i++)
        {
            await Task.Yield();
        }

        Assert.Equal((1, false), (form.ScannedRepos.Count, form.IsScanning));
        Assert.Contains("stopped", form.ScanStatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_stream_that_ends_without_its_closing_line_is_an_error_with_Retry()
    {
        _f.Server.ScanReposRows = [_app];
        _f.Server.ScanReposDropEnd = true;

        var form = await Open();

        Assert.Equal((true, Labels.SetupScanFailed, false), (form.HasScanError, form.ScanErrorText, form.IsScanning));
        _ = Assert.Single(form.ScannedRepos);
    }

    [Fact]
    public async Task The_next_ticked_repo_is_sent_only_after_the_job_before_it_ended()
    {
        _f.Server.ScanReposRows = [_app, _web];
        _f.Server.JobAnswers[AddJob] = RouteAnswer.Api("jobs-id", "running");
        var form = await Open();

        var adding = form.Add(Token);

        Assert.Equal([new AddRepoRequest("/work/app")], _f.Server.AddedRepos);
        Assert.Equal((true, "Add 2 repos", false), (form.IsSending, form.AddText, form.ScannedRepos[0].InProfile));

        _f.Server.JobAnswers[AddJob] = RouteAnswer.Api("jobs-id", "succeeded");
        await Finish(adding);

        Assert.Equal([new AddRepoRequest("/work/app"), new AddRepoRequest("/work/web")], _f.Server.AddedRepos);
        Assert.All(form.ScannedRepos, r => Assert.True(r.InProfile));
    }

    [Fact]
    public async Task A_repo_whose_job_failed_stays_ticked_and_says_so()
    {
        _f.Server.ScanReposRows = [_app];
        _f.Server.JobAnswers[AddJob] = RouteAnswer.Api("jobs-id", "failed");
        var form = await Open();

        await Finish(form.Add(Token));

        var row = Assert.Single(form.ScannedRepos);
        Assert.Equal((false, true, Labels.SetupRepoFailed), (row.InProfile, row.IsTicked, row.ErrorText));
    }

    [Fact]
    public async Task A_typed_folder_is_added_together_with_the_ticked_repos()
    {
        _f.Server.ScanReposRows = [_app];
        _f.Server.JobAnswers[AddJob] = RouteAnswer.Api("jobs-id", "succeeded");
        var form = await Open();

        form.Path = "/work/typed/";

        Assert.Equal("Add 2 repos", form.AddText);
        await Finish(form.Add(Token));
        Assert.Equal([new AddRepoRequest("/work/app"), new AddRepoRequest("/work/typed")], _f.Server.AddedRepos);
        Assert.Empty(form.Path);
    }

    [Fact]
    public async Task A_job_with_no_result_is_named_with_the_repos_that_were_not_tried()
    {
        _f.Server.ScanReposRows = [_app, _web];
        _f.Server.JobAnswers[AddJob] = RouteAnswer.Api("jobs-id", "running");
        _f.Serve("first-run");
        var setup = await _f.Read(Token);
        var step = setup.Steps.Single(s => string.Equals(s.Id, "repo", StringComparison.Ordinal));
        var form = step.Repo!; // why: the repo step attaches SetupRepoFormViewModel

        await Finish(form.Add(Token));

        Assert.Equal([new AddRepoRequest("/work/app")], _f.Server.AddedRepos);
        Assert.Equal("Added 0. No result yet for /work/app. Not tried: /work/web.", step.Note);
    }

    private async Task Finish(Task adding)
    {
        for (var i = 0; i < 200 && !adding.IsCompleted; i++)
        {
            _f.Clock.Advance(TimeSpan.FromMilliseconds(250));
            await Task.Yield();
        }

        await adding.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);
    }
}
