using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Queue;

/// <summary>Queue first-read failure plain sentence and ShellViewModel.RetryQueue recount (#3064).</summary>
[Lane(TestLane.Unit)]
public sealed class QueueStateButtonsTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    [Theory]
    [InlineData("SND-API-011", "views stalled at 12 (SND-LEDGER-002: busy), waiting for 12: run sindri views rebuild", "Couldn't load the queue. Sindri's views are behind.")]
    [InlineData("SND-LEDGER-002", "the ledger is busy", "Couldn't load the queue. The ledger is busy")]
    public void A_views_behind_failure_leaves_the_served_detail_out(string code, string detail, string expected) =>
        Assert.Equal(expected, Labels.QueueFailed(code, detail));

    [Fact]
    public Task First_read_failure_formats_a_plain_sentence_without_the_raw_code_and_RetryQueue_recounts() => UiThread.Run(async () =>
    {
        _records.Write(A.Record());
        _server.QueueView = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "The views didn't catch up within 2 s");
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _ = shell.Run(stop.Token);

        await Until(() => shell.State == ShellState.Normal && shell.Queue.HasProblem && shell.Attention.SummaryLine.Length > 0);
        var beforeSummary = shell.Attention.SummaryLine;

        Assert.Contains("Couldn't load the queue.", shell.Queue.ProblemText, StringComparison.Ordinal);
        Assert.DoesNotContain("The views didn't catch up within 2 s", shell.Queue.ProblemText, StringComparison.Ordinal);
        Assert.DoesNotContain("SND-API-011", shell.Queue.ProblemText, StringComparison.Ordinal);

        _server.QueueView = RouteAnswer.UiScenarios("queue", "fixture");
        await shell.RetryQueue();

        Assert.False(shell.Queue.HasProblem);
        Assert.Equal(string.Empty, shell.Queue.ProblemText);
        Assert.True(shell.Queue.Total > 0);
        Assert.NotEqual(beforeSummary, shell.Attention.SummaryLine, StringComparer.Ordinal);
        await stop.CancelAsync();
    }, Token);
}
