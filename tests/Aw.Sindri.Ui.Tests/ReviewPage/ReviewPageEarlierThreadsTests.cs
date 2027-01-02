using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>Issue 5604: when the threads can't be read again, the conversation panel comes as an error that still holds the threads of the last good read.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewPageEarlierThreadsTests
{
    private const string Reason = "Couldn't read threads: the thread read timed out";
    private const string Note = "threads from 00:00, couldn't read them again";
    private readonly ReviewPageFixture _f = new();

    [Fact]
    public async Task Earlier_threads_show_with_the_reason_and_the_strip_shows_no_tick()
    {
        var page = await _f.Opened("full", json =>
        {
            var panel = json["panels"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == "conversation")!;
            (panel["state"], panel["text"]) = ("error", Reason);
            json["strip"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject { ["panel"] = "conversation", ["text"] = Note });
        }, TestContext.Current.CancellationToken);

        var threads = page.Panels.Single(p => string.Equals(p.Id, "conversation", StringComparison.Ordinal));
        Assert.Equal((ReviewPanelState.Error, Reason, Note), (threads.State, threads.Text, threads.Summary));
        Assert.NotEmpty(threads.Threads);
        var part = page.Strip.Single(s => string.Equals(s.Panel, "conversation", StringComparison.Ordinal));
        Assert.Equal((Note, StateGlyph.Down, true), (part.Text, part.Glyph, part.ShowsGlyph));
    }
}
