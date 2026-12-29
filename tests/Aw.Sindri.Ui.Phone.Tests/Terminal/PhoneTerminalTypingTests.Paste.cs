using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Controls;
using static Aw.Sindri.Ui.Phone.Tests.Support.UiWait;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>What is asked before it is sent, and what is not sent at all.</summary>
public sealed partial class PhoneTerminalTypingTests
{
    [Fact]
    public Task Paste_sends_the_clipboard_as_one_paste() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        await window.Clipboard!.SetTextAsync("git status");

        Tap(terminal, "Paste");
        await Until(() => _terminals.Sent.Count > 0);

        Assert.Equal(["""{"t":"paste","text":"git status"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Pasting_more_than_one_line_asks_first_and_one_line_goes_straight_in() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        await window.Clipboard!.SetTextAsync("one\ntwo\nthree\n");

        Tap(terminal, "Paste");
        await Until(() => Asks(terminal, "Paste 3 lines? It starts with \"one\"."));
        Assert.Empty(_terminals.Sent);
        Tap(terminal, "Paste the lines");
        await Until(() => _terminals.Sent.Count == 1);
        await window.Clipboard!.SetTextAsync("ls\n");
        Tap(terminal, "Paste");
        await Until(() => _terminals.Sent.Count == 2);

        Assert.Equal(["""{"t":"paste","text":"one\ntwo\nthree\n"}""", """{"t":"paste","text":"ls"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Typed_text_of_more_than_one_line_asks_before_it_goes_as_a_paste() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);

        window.KeyTextInput("cd /tmp\nls\n");
        Dispatcher.UIThread.RunJobs();

        Assert.True(Asks(terminal, "Paste 2 lines? It starts with \"cd /tmp\"."));
        FrameFile.Save(window, "phone-terminal-paste-question");
        Assert.Empty(_terminals.Sent);
        Tap(terminal, "Paste the lines");
        Assert.Equal(["""{"t":"paste","text":"cd /tmp\nls\n"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Typed_text_of_one_line_goes_in_without_its_end() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);

        window.KeyTextInput("ls\n");

        Assert.Equal(["""{"t":"paste","text":"ls"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Theory]
    [InlineData("ls")]
    [InlineData(null)]
    public Task A_new_paste_closes_the_question_about_the_one_before(string? next) => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        await AskAbout(terminal, window, "one\ntwo");

        await window.Clipboard!.SetTextAsync(next ?? new string('x', TerminalSocketMessages.MaxPasteBytes + 1));
        Tap(terminal, "Paste");
        await Until(() => !Asks(terminal, "Paste 2 lines?"));

        Assert.False(Named<Button>(terminal, "Paste the lines").IsEffectivelyVisible);
        Assert.DoesNotContain(_terminals.Sent, static m => m.Contains("one", StringComparison.Ordinal));
        window.Close();
    });

    [Fact]
    public Task What_goes_out_is_the_text_that_was_shown_even_after_a_new_frame_and_a_new_clipboard() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        await AskAbout(terminal, window, "one\ntwo");

        await window.Clipboard!.SetTextAsync("three\nfour");
        var pane = terminal.View.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
        var before = pane.Height;
        link.Say(Screen(80));
        await Until(() => pane.Height > before);
        Assert.True(Asks(terminal, "Paste 2 lines? It starts with \"one\"."));
        Tap(terminal, "Paste the lines");

        Assert.Equal(["""{"t":"paste","text":"one\ntwo"}"""], _terminals.Sent, StringComparer.Ordinal);
        Assert.False(Named<Button>(terminal, "Paste the lines").IsEffectivelyVisible);
        window.Close();
    });

    [Fact]
    public Task The_question_shows_only_the_start_of_a_long_first_line() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);

        window.KeyTextInput("\n" + new string('x', 60) + "\nlast");
        Dispatcher.UIThread.RunJobs();

        Assert.True(Asks(terminal, "Paste 3 lines? It starts with \"" + new string('x', 40) + "\u2026\"."));
        FrameFile.Save(window, "phone-terminal-paste-long");
        Tap(terminal, "Cancel the paste");
        Assert.Empty(_terminals.Sent);
        window.Close();
    });

    [Fact]
    public Task A_question_from_before_a_drop_is_gone_on_the_next_connection() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var next = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        await AskAbout(terminal, window, "one\ntwo");

        link.Break();
        next.Say(Screen(40));
        await Until(() => link.Disposed && Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        Assert.False(Asks(terminal, "Paste 2 lines?"));
        Tap(terminal, "Paste the lines");

        Assert.Empty(_terminals.Sent);
        window.Close();
    });

    [Fact]
    public Task A_question_does_not_outlive_its_terminal() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var terminal = Open();
        var window = await Live(terminal, link);
        await AskAbout(terminal, window, "one\ntwo");

        terminal.Dispose();   // the phone shows another session now
        Tap(terminal, "Paste the lines");
        await Until(() => link.Disposed);

        Assert.Empty(_terminals.Sent);
        window.Close();
    });

    [Fact]
    public Task Typed_return_with_both_line_ends_is_the_enter_key() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);

        window.KeyTextInput("\r\n");

        Assert.Equal(["""{"t":"key","key":"Enter"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Theory]
    [InlineData(Key.Enter, PhysicalKey.Enter)]
    [InlineData(Key.Back, PhysicalKey.Backspace)]
    public Task Ctrl_on_the_bar_goes_off_instead_of_sending_a_plain_key(Key key, PhysicalKey physical) => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);

        Tap(terminal, "Ctrl");
        Press(window, key, physical);

        Assert.Empty(_terminals.Sent);
        Assert.False(Named<ToggleButton>(terminal, "Ctrl").IsChecked);
        window.Close();
    });

    [Fact]
    public Task Ctrl_on_the_bar_goes_off_instead_of_sending_a_return_that_came_as_text() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);

        Tap(terminal, "Ctrl");
        window.KeyTextInput("\n");

        Assert.Empty(_terminals.Sent);
        Assert.False(Named<ToggleButton>(terminal, "Ctrl").IsChecked);
        window.Close();
    });

    [Fact]
    public Task Ctrl_and_return_on_a_real_keyboard_do_not_send_a_plain_return() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);

        Press(window, Key.Enter, PhysicalKey.Enter, RawInputModifiers.Control);
        Press(window, Key.C, PhysicalKey.C, RawInputModifiers.Control);

        Assert.Equal(["""{"t":"key","key":"C-c"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    private static bool Asks(PhoneTerminal terminal, string words) => Words(terminal).Any(w => w?.StartsWith(words, StringComparison.Ordinal) == true);

    private static async Task AskAbout(PhoneTerminal terminal, Window window, string lines)
    {
        await window.Clipboard!.SetTextAsync(lines);
        Tap(terminal, "Paste");
        await Until(() => Asks(terminal, "Paste 2 lines?"));
    }
}
