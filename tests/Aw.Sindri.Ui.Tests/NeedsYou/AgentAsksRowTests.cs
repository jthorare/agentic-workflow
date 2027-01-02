using System.Net;
using System.Text;
using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.NeedsYou;

/// <summary>The row of a card whose agent waits for an answer (issue 6878): it is in the list and the number, it offers no action of its own, and it goes without a ledger event.</summary>
[Lane(TestLane.Integration)]
public sealed class AgentAsksRowTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static NeedsYouRowView Asking(string card) => new("agent-asks:" + card, "agent-asks", "agent · asked you a question", new SubjectRefView("card", card), Item: null, "Print the delivery list",
        "The agent asked you a question.", Repo: null, "colour", A.Noon, RecordedOnly: false, Notice: null, AnswerKind: null, PrimaryAction: null, [], "sindri board card agent " + card,
        Chip: null, Open: new NeedsYouOpenView("card/brd_1/" + card, "Answer in its terminal"));

    private static RouteAnswer Served(params string[] cards) => new(HttpStatusCode.OK, Encoding.UTF8.GetString(AwJson.Serialize(
        new NeedsYouList([.. cards.Select(Asking)], Empty: null, new AsOfView(1, 1, A.Noon, Rebuilding: false, Stalled: false)), SindriApiClient.Json)));

    [Fact]
    public void The_row_is_listed_as_asking_with_no_action_and_no_dismiss()
    {
        var feed = NeedsYouMapper.Map(new NeedsYouList([Asking("crd_1"), Asking("crd_2")], Empty: null, new AsOfView(1, 1, A.Noon, Rebuilding: false, Stalled: false)), new CommandList([]), new HomeCounts(0, 0, 0));

        Assert.Empty(feed.Notices);
        Assert.Equal(2, feed.Rows.Count);
        Assert.All(feed.Rows, static r => Assert.Empty(r.Actions));
        Assert.Equal(["ASKS", "ASKS"], feed.Rows.Select(static r => r.Chip?.Word ?? ""), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_row_that_went_without_an_event_leaves_at_the_next_beat()
    {
        var api = new FakeSindriApi { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = Served("crd_1", "crd_2") };
        var clock = new FakeTimeProvider(A.Noon);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(AgentAsksRowTests).Assembly).Dispatch(async () =>
        {
            var records = new InMemoryEndpointRecords();
            records.Write(A.Record());
            var shell = new ShellViewModel(records, api, clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
            await shell.Restore(Token);
            var window = new ShellWindow { DataContext = shell, Width = 1440, Height = 900 };
            try
            {
                window.Show();
                _ = shell.Run(stop.Token);
                await Wait(() => shell.NeedsYou.Count == 2);
                Assert.Equal(2, shell.NeedsYou.Count);

                api.NeedsYouView = Served("crd_2");   // answered in the terminal: no event says so
                clock.Advance(HealthViewModel.PingEvery);

                await Wait(() => shell.NeedsYou.Count == 1);
                Assert.Equal(1, shell.NeedsYou.Count);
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

    private static async Task Wait(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
        }
    }
}
