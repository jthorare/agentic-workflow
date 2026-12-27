using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Notifications;

namespace Aw.Sindri.Tests.Notifications;

/// <summary>What shows a banner, and what a click on it does: terminal-notifier runs 'sindri-ui &lt;link&gt;'; without it, or without a safe link, no banner is shown (osascript's click opens Script Editor).</summary>
[Lane(TestLane.Unit)]
public sealed class NotifierCommandTests
{
    private const string Ui = "/opt/sindri/sindri-ui";
    private const string Notifier = "/opt/homebrew/bin/terminal-notifier";

    [Fact]
    public void With_terminal_notifier_and_a_link_a_click_runs_the_app_with_the_link()
    {
        var command = NotifierCommand.For("Sindri: ITM-01JN2/design/1", "Waiting for you.", "workflow/ITM-01JN2/design/1", Notifier, Ui);

        Assert.Equal(Notifier, command.File);
        Assert.Equal(["-title", "Sindri: ITM-01JN2/design/1", "-message", "Waiting for you.", "-execute", "'/opt/sindri/sindri-ui' workflow/ITM-01JN2/design/1"], command.Arguments, StringComparer.Ordinal);
    }

    [Fact]
    public void Notify_send_gets_the_title_and_a_body_with_no_markup()
    {
        var command = NotifierCommand.ForNotifySend("Waiting for you", "Something waits for you on the board <b>R&D.", "/usr/bin/notify-send");

        Assert.Equal("/usr/bin/notify-send", command.File);
        Assert.Equal(["--app-name=Sindri", "--", "Waiting for you", "Something waits for you on the board &lt;b&gt;R&amp;D."], command.Arguments, StringComparer.Ordinal);
    }

    [Fact]
    public void Notify_send_shows_a_backslash_as_it_is_written()
    {
        var command = NotifierCommand.ForNotifySend("Waiting for you", @"Something waits for you on the board \74b\76Sales\n.", "/usr/bin/notify-send");

        Assert.Equal(@"Something waits for you on the board \\74b\\76Sales\\n.", command.Arguments[^1]);
    }

    [Fact]
    public void A_path_with_a_quote_is_quoted_for_the_shell()
    {
        var command = NotifierCommand.For("t", "x", "workflow/a", Notifier, "/Users/o'neil/sindri-ui");

        Assert.Equal("'/Users/o'\\''neil/sindri-ui' workflow/a", command.Arguments[^1]);
    }

    [Fact]
    public void The_app_is_the_one_AW_SINDRI_UI_names_else_sindri_ui_next_to_the_program()
    {
        Assert.Equal("/custom/ui", NotifierCommand.UiBinary(_ => "/custom/ui", "/opt/sindri"));
        Assert.Equal(Path.Combine("/opt/sindri", "sindri-ui"), NotifierCommand.UiBinary(_ => null, "/opt/sindri"));
    }

    // terminal-notifier reads each value as a property list or a new option, so these first characters need a backslash, which it takes off
    [Theory]
    [InlineData("[FRN] fix", @"\[FRN] fix")]
    [InlineData("(draft) fix", @"\(draft) fix")]
    [InlineData("{x} fix", @"\{x} fix")]
    [InlineData("\"Quoted\" fix", @"\""Quoted"" fix")]
    [InlineData("<b> fix", @"\<b> fix")]
    [InlineData("-n is ignored", @"\-n is ignored")]
    [InlineData(@"\o/ fix", @"\\o/ fix")]
    [InlineData("Fix [this]", "Fix [this]")]
    public void A_value_that_terminal_notifier_would_misread_is_escaped(string written, string passed)
    {
        var command = NotifierCommand.For(written, written, "card/brd-1/crd-1", Notifier, Ui);

        Assert.Equal((passed, passed), (command.Arguments[1], command.Arguments[3]));
    }

    [Fact]
    public void A_banner_is_shown_only_when_its_click_opens_the_app()
    {
        Assert.True(NotifierCommand.Shows("needs-you/desk:WFI-a", Notifier));
        Assert.False(NotifierCommand.Shows("needs-you/desk:WFI-a", terminalNotifier: null));   // osascript's click opens Script Editor, so no banner
        Assert.False(NotifierCommand.Shows(deepLink: null, Notifier));
        Assert.False(NotifierCommand.Shows("needs-you/x; echo hi", Notifier));
    }
}
