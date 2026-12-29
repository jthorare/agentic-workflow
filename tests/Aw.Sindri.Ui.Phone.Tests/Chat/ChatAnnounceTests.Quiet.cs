using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Tests.SessionPage;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <content>How often it speaks, what of a message it says, and what counts as new.</content>
public sealed partial class ChatAnnounceTests
{
    // why: iOS queues what is announced, so an agent that writes a lot would talk without end
    [Fact]
    public Task Messages_in_quick_reads_wait_and_are_said_together() => OnUi(() =>
    {
        _state = "working";
        var (window, chat) = Open();

        foreach (var (seq, text) in new[] { (2, "Two."), (3, "Three."), (4, "Four.") })
        {
            _talk.Add(Mate(seq, text));
            Seconds(1);
        }

        Assert.Equal(["Mate says: Two."], _said);
        Seconds(10);

        Assert.Equal(["Mate says: Two.", "2 new messages. Four."], _said);
        Close(window, chat);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("1. Fix the export", "Fix the export")]
    [InlineData("- Run the tests.\n- Push.", "Run the tests.")]
    [InlineData("## Summary", "Summary")]
    [InlineData("```csharp\nvar a = 1;\n```", "a piece of code")]
    [InlineData("```\nls\n```\nThat lists them. Then stop.", "That lists them.")]
    [InlineData("```ls```\nThat lists them.", "That lists them.")]
    [InlineData("See [the report](https://example.com/a.html). Then push.", "See the report.")]
    [InlineData("Open http://localhost:5000/a. Then stop.", "Open a link.")]
    [InlineData("https://example.com/x", "a link")]
    [InlineData("**Done.** Next comes the push.", "Done.")]
    public Task The_first_real_sentence_is_said(string text, string said) => OnUi(() =>
    {
        var (window, chat) = Open();

        _talk.Add(Mate(2, text));
        Read(1);

        Assert.Equal(["Mate says: " + said], _said);
        Close(window, chat);
        return Task.CompletedTask;
    });

    // why: a pattern that runs past its limit would end the reads, so the second message would never be said
    [Fact]
    public Task A_very_long_line_of_bold_marks_is_said_and_the_reads_go_on() => OnUi(() =>
    {
        var (window, chat) = Open();

        _talk.Add(Mate(2, string.Concat(Enumerable.Repeat("**a ", 5000))));
        Read(3);
        _talk.Add(Mate(3, "Done."));
        Read(3);

        Assert.Equal(2, _said.Count);
        Assert.StartsWith("Mate says: **a **a", _said[0], StringComparison.Ordinal);
        Assert.InRange(_said[0].Length, 150, "Mate says: ".Length + 200);
        Assert.Equal("Mate says: Done.", _said[1]);
        Close(window, chat);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_blank_message_is_not_said() => OnUi(() =>
    {
        var (window, chat) = Open();

        _talk.AddRange([Mate(2, string.Empty), Mate(3, " \n ")]);
        Read(3);
        Assert.Empty(_said);
        _talk.AddRange([Mate(4, "Done."), Mate(5, "  ")]);
        Read(3);

        Assert.Equal(["Mate says: Done."], _said);
        Close(window, chat);
        return Task.CompletedTask;
    });

    [Fact]
    public Task What_a_chat_that_comes_late_already_holds_is_not_said() => OnUi(() =>
    {
        _conversation = null;
        var (window, chat) = Open();

        _conversation = "a";
        _talk.AddRange([Mate(2, "Two."), Mate(3, "Three.")]);
        Read(3);
        Assert.Empty(_said);
        _talk.Add(Mate(4, "Four."));
        Read(3);

        Assert.Equal(["Mate says: Four."], _said);
        Close(window, chat);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Another_transcript_on_an_open_page_is_not_said() => OnUi(() =>
    {
        var (window, chat) = Open();

        _conversation = "b";
        _talk.AddRange([Mate(2, "Two."), Mate(3, "Three.")]);
        Read(3);
        Assert.Empty(_said);
        _talk.Add(Mate(4, "Four."));
        Read(3);

        Assert.Equal(["Mate says: Four."], _said);
        Close(window, chat);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task What_came_during_a_lost_link_is_said_only_on_a_page_that_stayed(bool left) => OnUi(() =>
    {
        var computer = new FakeSession();
        var page = new SessionTab(new WallTarget("claude-code", "s1"), computer, computer.Open, computer, _clock);
        IPhoneTab tab = page;
        page.Chat.Announce = _said.Add;
        var window = Show(new SessionPageView { DataContext = page });
        page.Shown(on: true);
        Dispatcher.UIThread.RunJobs();

        tab.Keep(picture: true);
        page.Shown(on: false);
        computer.Now = FakeSession.View("idle", FakeSession.Said(1, "mate", "Ready."), FakeSession.Said(2, "mate", "Done."));
        tab.Keep(picture: false);
        if (left)
        {
            tab.LookedAway();
        }

        page.Shown(on: true);
        Read(1);

        string[] expected = left ? [] : ["Claude Code says: Done."];
        Assert.Equal(expected, _said);
        window.Close();
        page.Dispose();
        return Task.CompletedTask;
    });

    private void Seconds(int count)
    {
        for (var i = 0; i < count; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            Dispatcher.UIThread.RunJobs();
        }
    }
}
