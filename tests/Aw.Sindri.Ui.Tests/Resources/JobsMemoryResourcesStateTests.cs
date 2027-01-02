using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Resources;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Jobs;
using Aw.Sindri.Ui.Tests.Memory;
using Aw.Sindri.Ui.ViewModels.Memory;
using Aw.Sindri.Ui.ViewModels.Resources;

namespace Aw.Sindri.Ui.Tests.Resources;

/// <summary>State buttons and plain errors for Jobs, Memory and Resources (#3061).</summary>
[Lane(TestLane.Unit)]
public sealed class JobsMemoryResourcesStateTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unreadable_jobs_raises_Restart_Requested_and_reflects_shell_restart_state()
    {
        var f = new JobsFixture();
        f.Server.JobsAnswer = new RouteAnswer(HttpStatusCode.OK, "[]");
        var page = f.Page();
        page.SetShown(shown: true);
        await page.Refresh(_url, Token);
        var asked = 0;
        page.Restart.Requested += (_, _) => asked++;

        page.Restart.Sync(canStart: true, restarting: false, string.Empty);
        page.Restart.Request();
        Assert.Equal((true, true, true, 1), (page.IsUnreadable, page.Restart.CanShow, page.Restart.CanRestart, asked));

        page.Restart.Sync(canStart: true, restarting: false, "Runs are still open. Restart again when they have ended.");
        Assert.Equal((true, "Runs are still open. Restart again when they have ended."), (page.Restart.HasProblem, page.Restart.Problem));
    }

    [Fact]
    public async Task Unreadable_memory_raises_Restart_Requested_and_reflects_shell_restart_state()
    {
        var f = new MemoryFixture();
        f.Server.MemoryListError = new Error("SND-UI-003", ErrorKind.Invalid, "bad json");
        var page = f.Page();
        page.SetShown(shown: true);
        await page.Refresh(_url, Token);
        var asked = 0;
        page.Restart.Requested += (_, _) => asked++;

        page.Restart.Sync(canStart: true, restarting: false, string.Empty);
        page.Restart.Request();
        Assert.Equal((true, true, true, 1), (page.IsUnreadable, page.Restart.CanShow, page.Restart.CanRestart, asked));

        page.Restart.Sync(canStart: true, restarting: false, "Runs are still open. Restart again when they have ended.");
        Assert.Equal((true, "Runs are still open. Restart again when they have ended."), (page.Restart.HasProblem, page.Restart.Problem));
    }

    [Fact]
    public async Task Memory_create_and_search_errors_have_no_raw_code_and_offer_retry()
    {
        var f = new MemoryFixture();
        var page = await f.Shown(Token);
        f.Server.MemoryWriteError = new Error("SND-MEM-002", ErrorKind.Conflict, "That name is taken.");
        page.NewName = "team-notes";

        await page.CreateStore(Token);

        Assert.True(page.ShowCreateRetry);
        Assert.Contains("That name is taken.", page.CreateError, StringComparison.Ordinal);
        Assert.DoesNotContain("SND-MEM-002", page.CreateError, StringComparison.Ordinal);

        var missing = new MemorySearchViewModel(f.Server, () => _url, "gone", f.Clock, (_, _) => Task.CompletedTask, (_, _) => Task.CompletedTask) { Query = "x" };
        await missing.Run(Token);

        Assert.True(missing.HasError);
        Assert.DoesNotContain("SND-", missing.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Memory_create_error_drops_bidirectional_overrides_from_the_served_message()
    {
        var f = new MemoryFixture();
        var page = await f.Shown(Token);
        f.Server.MemoryWriteError = new Error("SND-MEM-002", ErrorKind.Conflict, "name \u202Eextra is taken.");
        page.NewName = "team-notes";

        await page.CreateStore(Token);

        Assert.DoesNotContain("\u202E", page.CreateError, StringComparison.Ordinal);
        Assert.Contains("extra is taken.", page.CreateError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Memory_create_with_blank_name_offers_no_retry_button()
    {
        var f = new MemoryFixture();
        var page = await f.Shown(Token);

        await page.CreateStore(Token);

        Assert.True(page.HasCreateError);
        Assert.False(page.ShowCreateRetry);
    }

    [Fact]
    public async Task Resources_purge_failure_hides_raw_code_and_RetryPurge_asks_that_owner_again()
    {
        var server = new FakeSindriApi();
        server.SeedResources(new ResourceView("workflow:triage", "database", "triage.db", 1024, "/state/triage.db"));
        server.PurgeResourcesError = new Error("SND-RES-003", ErrorKind.Conflict, "workflow:triage has a run in progress");
        var page = new ResourcesPageViewModel(server);
        await page.Refresh(_url, Token);
        var row = Assert.Single(page.Rows);
        row.AskPurge();

        await row.ConfirmPurge(Token);

        Assert.True(page.ShowPurgeRetry);
        Assert.Contains("workflow:triage has a run in progress", page.NoteText, StringComparison.Ordinal);
        Assert.DoesNotContain("SND-RES-003", page.NoteText, StringComparison.Ordinal);

        server.PurgeResourcesError = null;
        page.RetryPurge();

        Assert.True(row.IsConfirming);
        Assert.Equal(["list", "purge workflow:triage"], server.ResourceCallLog);   // why: a retry never deletes without the question

        await row.ConfirmPurge(Token);

        Assert.False(page.ShowPurgeRetry);
        Assert.Empty(page.Rows);
        Assert.Equal(["list", "purge workflow:triage", "purge workflow:triage", "list"], server.ResourceCallLog);
    }

    [Fact]
    public async Task Resources_purge_retry_clears_when_another_purge_succeeds_or_owner_disappears()
    {
        var server = new FakeSindriApi();
        server.SeedResources(
            new ResourceView("workflow:a", "database", "a.db", 1024, "/state/a.db"),
            new ResourceView("workflow:b", "database", "b.db", 1024, "/state/b.db"));
        var page = new ResourcesPageViewModel(server);
        await page.Refresh(_url, Token);

        server.PurgeResourcesError = new Error("SND-RES-003", ErrorKind.Conflict, "busy");
        page.Rows[0].AskPurge();
        await page.Rows[0].ConfirmPurge(Token);
        Assert.True(page.ShowPurgeRetry);

        server.PurgeResourcesError = null;
        page.Rows[1].AskPurge();
        await page.Rows[1].ConfirmPurge(Token);
        Assert.False(page.ShowPurgeRetry);

        server.PurgeResourcesError = new Error("SND-RES-003", ErrorKind.Conflict, "busy");
        page.Rows[0].AskPurge();
        await page.Rows[0].ConfirmPurge(Token);
        Assert.True(page.ShowPurgeRetry);

        server.SeedResources();
        await page.Refresh(_url, Token);
        Assert.False(page.ShowPurgeRetry);
    }
}
