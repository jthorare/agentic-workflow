using System.Net;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Notices;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.NeedsYou;

/// <summary>Needs you holds what waits for an answer or an action; plain notices and failed runs don't bury a question (issue 5814).</summary>
[Lane(TestLane.Integration)]   // why: its window tests build the whole shell, over 10 s on a loaded box for whichever runs first
public sealed class HomeNoticesTests
{
    private static NeedsYouEntry Row(string id, string kind, NeedsYouUrgency urgency = NeedsYouUrgency.Colour, string subject = "watch.1:1") =>
        new(id, urgency) { Kind = kind, Title = "Ship it?", Subject = new NeedsYouSubject("workflow-run", subject) };

    private static NeedsYouEntry Notice(int minutes) =>
        Row(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"workflow-notify:watch@1:{minutes}:notify"), "workflow-notify", NeedsYouUrgency.Pulse) with { Since = A.Noon.AddMinutes(minutes) };

    [Fact]
    public async Task Clear_all_names_the_notices_listed_when_pressed_in_one_request()
    {
        var answer = new TaskCompletionSource<string>();
        List<IReadOnlyList<ShownNotice>> sent = [];
        var notices = new NoticesViewModel(TimeProvider.System, shown =>
        {
            sent.Add(shown);
            return answer.Task;
        });
        notices.Update([.. Enumerable.Range(1, 7).Select(Notice)]);
        Assert.Equal((7, 5, true), (notices.Count, notices.Rows.Count, notices.HasOverflow));
        Assert.Equal("Clear all 7", notices.ClearAllText);
        Assert.Equal(Notice(7).Id, notices.Rows[0].Id);   // newest first

        var clearing = notices.ClearAll();
        notices.Update([.. Enumerable.Range(1, 8).Select(Notice)]);   // one arrives while the clear is on its way
        await notices.ClearAll();                                     // and a second press does nothing
        answer.SetResult("");
        await clearing;

        var shown = Assert.Single(sent);
        Assert.Equal(7, shown.Count);
        Assert.DoesNotContain(shown, static n => n.Id == Notice(8).Id);
        Assert.True(notices.CanClear);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // GET /sindri/needs-you with these plain notes
    private static RouteAnswer Served(params int[] notes) => new(HttpStatusCode.OK, Encoding.UTF8.GetString(AwJson.Serialize(
        new NeedsYouList(
            [.. notes.Select(static n => new NeedsYouRowView(Notice(n).Id, "workflow-notify", "note", new SubjectRefView("workflow-run", "watch.1:1"), Item: null, "Review watch", "", Repo: null, "pulse", A.Noon.AddMinutes(n), RecordedOnly: false, Notice: null, AnswerKind: null, PrimaryAction: null, [], "", Chip: null, Open: null))],
            Empty: null,
            new AsOfView(1, 1, A.Noon, Rebuilding: false, Stalled: false)),
        SindriApiClient.Json)));

    private static async Task WithHome(FakeSindriApi api, int notes, Func<ShellViewModel, ShellWindow, Task> check)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(HomeNoticesTests).Assembly).Dispatch(async () =>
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
    public Task A_notice_names_the_workflow_that_posted_it() =>
        WithHome(new FakeSindriApi { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = Served(1) }, 1, (_, window) =>
        {
            var named = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.Name == "NoticeWorkflow");

            Assert.Equal(("watch", true), (named.Text, named.IsEffectivelyVisible));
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
            Assert.Equal(Notice(1).Id, Assert.Single(shell.Notices.Rows).Id);
        });
    }

    [Fact]
    public void Home_heads_a_workflows_failed_runs_with_their_count()
    {
        var list = new NeedsYouViewModel(new Preferences(new InMemoryPreferencesStore()), new StillMotion(), TimeProvider.System);

        list.Update(new NeedsYouFeed([Row("run-failed:watch@1:2", "run-failed", subject: "watch.1:2"), Row("run-failed:watch@1:1", "run-failed"), Row("run-failed:digest@1:1", "run-failed", subject: "digest.1:1")], ""));

        Assert.Equal(["watch · 2 failed runs", "", "digest · 1 failed run"], list.Rows.Select(static r => r.GroupHeading), StringComparer.Ordinal);
    }

    [Fact]
    public void A_question_is_not_named_as_failed()
    {
        var row = new NeedsYouSeenViewModel(new Preferences(new InMemoryPreferencesStore()), new StillMotion(), TimeProvider.System);
        row.Update([Row("question:watch@1:1:ask", "question")], ["question:watch@1:1:ask"]);

        Assert.StartsWith("needs your answer, ", Assert.Single(row.Rows).AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public void Failed_runs_are_headed_by_their_workflow_in_the_order_served()
    {
        NeedsYouEntry[] rows =
        [
            Row("run-failed:watch@1:2", "run-failed", subject: "watch.1:2"),
            Row("run-failed:watch@1:1", "run-failed", subject: "watch.1:1"),
            Row("run-failed:digest@1:1", "run-failed", subject: "digest.1:1"),
        ];

        var groups = NeedsYouGrouping.Split(rows, static r => r);

        Assert.Equal(["watch · failed runs", "digest · failed runs"], groups.Select(static g => g.Heading), StringComparer.Ordinal);
        Assert.Equal([2, 1], groups.Select(static g => g.Rows.Count));
    }
}
