using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Resources;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Memory;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Memory;
using Aw.Sindri.Ui.ViewModels.Resources;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Memory;
using Aw.Sindri.Ui.Views.Resources;

namespace Aw.Sindri.Ui.Tests.Resources;

/// <summary>Restart and Try again buttons on Jobs, Memory and Resources pages in headless windows (#3061).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class JobsMemoryResourcesStateViewTests : FrameHost
{
    private static void Click(Visual within, string name) => Named<Button>(within, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task Unreadable_jobs_shows_only_Restart_and_stale_reload_shows_Try_again_that_recovers() => OnUi(async () =>
    {
        Starter = new FakeSindriStarter();
        Server.JobsAnswer = RouteAnswer.Api("jobs", "running");
        var (window, shell) = await Connected(width: 1200, height: 900);
        shell.GoTo(PageId.Jobs);
        await Until(window, () => shell.Jobs.Rows.Count > 0);

        Server.JobsAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "behind");
        await shell.Jobs.Refresh(shell.Health.ApiUrl()!, Token);
        Settle(window);
        Assert.True(Visible(window, "JobsRetry"));
        Assert.False(Visible(window, "JobsRestart"));

        Server.JobsAnswer = RouteAnswer.Api("jobs", "running");
        Click(window, "JobsRetry");
        await Until(window, () => !shell.Jobs.IsStale && !shell.Jobs.IsDimmed);

        Server.JobsAnswer = new RouteAnswer(HttpStatusCode.OK, "[]");
        await shell.Jobs.Refresh(shell.Health.ApiUrl()!, Token);
        Settle(window);
        Assert.True(Visible(window, "JobsRestart"));
        Assert.False(Visible(window, "JobsRetry"));

        Click(window, "JobsRestart");
        await Until(window, () => shell.Start.Stage == StartStage.Starting);
    });

    [Fact]
    public Task Memory_unreadable_search_and_create_errors_show_buttons_that_retry_and_restart() => OnUi(async () =>
    {
        var f = new MemoryFixture();
        var page = await f.Shown(Token);
        page.Restart.Sync(canStart: true, restarting: false, string.Empty);
        var restarted = 0;
        page.Restart.Requested += (_, _) => restarted++;
        var window = new Window { Width = 1200, Height = 900, Content = new ScrollViewer { Content = new MemoryPage { DataContext = page } } };
        window.Show();
        try
        {
            await RetriesACreate(window, f, page);
            await RetriesASearch(window, f, page);

            f.Server.MemoryListError = new Error("SND-UI-003", ErrorKind.Invalid, "bad json");
            await page.Refresh(MemoryFixture.Url, Token);
            Settle(window);
            Assert.True(Visible(window, "MemoryRestart"));
            Assert.False(Visible(window, "MemoryRetry"));

            Click(window, "MemoryRestart");
            await Until(window, () => restarted == 1);
        }
        finally
        {
            window.Close();
        }
    });

    private static async Task RetriesACreate(Window window, MemoryFixture f, MemoryPageViewModel page)
    {
        Settle(window);
        f.Server.MemoryWriteError = new Error("SND-MEM-002", ErrorKind.Conflict, "That name is taken.");
        Named<TextBox>(window, "MemoryNewName").Text = "team-extra";
        Click(window, "MemoryCreateButton");
        await Until(window, () => Visible(window, "MemoryCreateRetry"));

        f.Server.MemoryWriteError = null;
        Click(window, "MemoryCreateRetry");
        await Until(window, () => !page.HasCreateError && page.Stores.Count == 2);
    }

    private static async Task RetriesASearch(Window window, MemoryFixture f, MemoryPageViewModel page)
    {
        var store = Assert.Single(page.Stores, s => string.Equals(s.Name, MemoryFixture.Store, StringComparison.Ordinal));
        store.IsOpen = true;
        store.Search.Query = "deploys";
        Settle(window);
        var body = window.GetVisualDescendants().OfType<StackPanel>().Single(p => string.Equals(p.Name, "MemoryStoreBody", StringComparison.Ordinal) && ReferenceEquals(p.DataContext, store));   // why: each store has its own search
        f.Server.GoDown();
        Click(body, "MemorySearchButton");
        await Until(window, () => Visible(body, "MemorySearchRetry"));

        f.Server.ComeUp();
        Click(body, "MemorySearchRetry");
        await Until(window, () => !store.Search.HasError && store.Search.HasSearched);
    }

    [Fact]
    public Task Memory_unreadable_restarts_through_the_shell() => OnUi(async () =>
    {
        Starter = new FakeSindriStarter();
        Server.MemoryListError = new Error("SND-UI-003", ErrorKind.Invalid, "bad json");
        var (window, shell) = await Connected(width: 1200, height: 900);
        shell.GoTo(PageId.Memory);

        await Until(window, () => shell.MemoryPage.IsUnreadable);
        Assert.True(Visible(window, "MemoryRestart"));

        Click(window, "MemoryRestart");
        await Until(window, () => shell.Start.Stage == StartStage.Starting);
    });

    [Fact]
    public Task Resources_purge_failure_shows_Try_again_without_raw_code() => OnUi(async () =>
    {
        var server = new FakeSindriApi();
        server.SeedResources(new ResourceView("workflow:triage", "database", "triage.db", 1024, "/state/triage.db"));
        server.PurgeResourcesError = new Error("SND-RES-003", ErrorKind.Conflict, "workflow:triage has a run in progress");
        var page = new ResourcesPageViewModel(server);
        await page.Refresh(new Uri("http://127.0.0.1:7410/"), Token);
        var window = new Window { Width = 1200, Height = 900, Content = new ScrollViewer { Content = new ResourcesPage { DataContext = page } } };
        window.Show();
        try
        {
            Settle(window);
            Click(window, "ResourcePurge");
            Settle(window);
            Click(window, "ResourcePurgeConfirm");
            await Until(window, () => Visible(window, "ResourcesPurgeRetry"));

            Assert.DoesNotContain("SND-RES-003", Named<TextBlock>(window, "ResourcesNote").Text, StringComparison.Ordinal);

            server.PurgeResourcesError = null;
            Click(window, "ResourcesPurgeRetry");
            Settle(window);
            Assert.True(Visible(window, "ResourcePurgeConfirm"));
            _ = Assert.Single(page.Rows);

            Click(window, "ResourcePurgeConfirm");
            await Until(window, () => page.Rows.Count == 0);
        }
        finally
        {
            window.Close();
        }
    });
}
