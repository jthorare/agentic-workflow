using System.Net;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Notices;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.NeedsYou;

/// <summary>The Needs you notices in Home's own window: a real headless frame, so the integration lane (issue 5814).</summary>
[Lane(TestLane.Integration)]
public sealed class HomeNoticesViewTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // GET /sindri/needs-you with these plain notes
    private static RouteAnswer Served(params int[] notes) => new(HttpStatusCode.OK, Encoding.UTF8.GetString(AwJson.Serialize(
        new NeedsYouList(
            [.. notes.Select(static n => new NeedsYouRowView(HomeNoticesTests.Notice(n).Id, "workflow-notify", "note", Subject: null, Item: null, "Review watch", "", Repo: null, "pulse", A.Noon.AddMinutes(n), RecordedOnly: false, Notice: null, AnswerKind: null, PrimaryAction: null, [], "", Chip: null, Open: null))],
            Empty: null,
            new AsOfView(1, 1, A.Noon, Rebuilding: false, Stalled: false)),
        SindriApiClient.Json)));

    private static async Task WithHome(FakeSindriApi api, int notes, Func<ShellViewModel, ShellWindow, Task> check)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(HomeNoticesViewTests).Assembly).Dispatch(async () =>
        {
            var records = new InMemoryEndpointRecords();
            records.Write(A.Record());
            var shell = new ShellViewModel(records, api, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
            await shell.Restore(Token);
            var window = new ShellWindow { DataContext = shell, Width = 1440, Height = 900 };
            try
            {
                window.Show();
                _ = shell.Run(stop.Token);
                for (var i = 0; i < 300 && shell.Notices.Count != notes; i++)
                {
                    await Task.Delay(10, Token);
                    Dispatcher.UIThread.RunJobs();
                }

                Assert.Equal(notes, shell.Notices.Count);
                window.UpdateLayout();
                await check(shell, window);
            }
            finally
            {
                await stop.CancelAsync();
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
    }

    [Fact]
    public Task Clear_all_says_how_many_it_clears_and_is_named_so() =>
        WithHome(new FakeSindriApi { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = Served(1, 2, 3, 4, 5, 6, 7) }, 7, (_, window) =>
        {
            var button = window.GetVisualDescendants().OfType<Button>().Single(static b => b.Name == "ClearAllNotices");

            Assert.Equal("Clear all 7", AutomationProperties.GetName(button));
            Assert.Equal("Clear all 7", Assert.Single(button.GetVisualDescendants().OfType<TextBlock>()).Text);
            return Task.CompletedTask;
        });

    [Fact]
    public Task A_clear_that_fails_part_way_says_so_and_keeps_the_note_still_there()
    {
        var api = new FakeSindriApi { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = Served(1, 2) };
        return WithHome(api, 2, async (shell, _) =>
        {
            // the first run's notes were cleared, the next append failed: the list now serves only that one
            api.ClearNoticesRefusal = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-001", "the ledger is closed");
            api.NeedsYouView = Served(1);

            await shell.Notices.ClearAll();

            Assert.Contains("the ledger is closed", shell.Notices.Problem, StringComparison.Ordinal);
            Assert.True(shell.Notices.HasProblem);
            Assert.Equal(HomeNoticesTests.Notice(1).Id, Assert.Single(shell.Notices.Rows).Id);
        });
    }
}
