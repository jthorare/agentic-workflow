using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// The two tmux allowlists (agents spec §15.2; A7 red): table-driven. The foreign list reads and types only. The launch list adds start, resize, discovery and a kill-session of a
/// 'sindri-&lt;actId&gt;' name. A8 adds the terminal verbs' rows to these tables. Whether the launcher's own 'snd-' sessions are ended through this class is decided in step 3 (they are not in the spec's list).
/// </summary>
public sealed class TmuxAllowlistTests
{
    private const string Session = "sindri-k3j9x0a1";

    private static string[] Args(params string[] args) => args;

    public static TheoryData<string[]> ForeignAccepts =>
    [
        Args("capture-pane", "-e", "-p", "-t", "%3"),
        Args("capture-pane", "-e", "-p", "-t", "%3", "-S", "-200", "-E", "-1"),
        Args("capture-pane", "-e", "-p", "-t", "%3", "-S", "-37", "-E", "-2"),
        Args("capture-pane", "-e", "-p", "-t", "%3", "-S", "0", "-E", "35"),
        Args("send-keys", "-t", "%3", "-l", "--", "hello world"),
        Args("send-keys", "-t", "%3", "Enter"),
        Args("send-keys", "-t", "%3", "Escape"),
        Args("send-keys", "-t", "%3", "PageUp"),
        Args("send-keys", "-t", "%3", "F12"),
        Args("send-keys", "-t", "%3", "C-c"),
        Args("send-keys", "-t", "%3", "M-x"),
        Args("load-buffer", "-b", "sindri-paste-0123456789ab", "-"),
        Args("paste-buffer", "-p", "-d", "-b", "sindri-paste-0123456789ab", "-t", "%3"),
        Args("delete-buffer", "-b", "sindri-paste-0123456789ab"),
        Args("display-message", "-p", "-t", "%3", "#{pane_dead}"),
        Args("list-clients", "-t", "main"),
        Args("list-panes", "-t", "main", "-s", "-F", "#{pane_id}"),
        Args("display-message", "-p", "-t", "%12", "#{cursor_x} #{cursor_y} #{pane_width} #{pane_height} #{pane_in_mode} #{alternate_on} #{pane_dead} #{pane_dead_status}"),
        Args("send-keys", "-t", "%3", "BTab"),
        Args("send-keys", "-t", "%3", "BSpace"),
        Args("send-keys", "-t", "%3", "DC"),
        Args("send-keys", "-t", "%3", "F1"),
        Args("send-keys", "-t", "%3", "C-z"),
        Args("send-keys", "-t", "%3", "M-a"),
    ];

    public static TheoryData<string[]> ForeignRefuses =>
    [
        Args("attach"),
        Args("attach-session", "-t", "main"),
        Args("copy-mode", "-t", "%3"),
        Args("kill-session", "-t", "main"),
        Args("kill-server"),
        Args("kill-pane", "-t", "%3"),
        Args("kill-window", "-t", "%3"),
        Args("new-session", "-d", "-s", Session),
        Args("set-option", "-t", "main", "remain-on-exit", "on"),
        Args("set-option", "-w", "-t", Session, "window-size", "latest"),
        Args("resize-window", "-t", "main", "-x", "100", "-y", "30"),
        Args("select-window", "-t", "main:1"),
        Args("send-keys", "-t", "%3", "F13"),
        Args("send-keys", "-t", "%3", "F0"),
        Args("send-keys", "-t", "%3", "C-A"),
        Args("send-keys", "-t", "%3", "Space"),
        Args("kill-session", "-t", "sindri-k3j9x0a1"),
        Args("capture-pane", "-e", "-p", "-t", "main:0.1"),
        Args("send-keys", "-t", "%3", "C-1"),
        Args("send-keys", "-t", "%3", "M-ab"),
        Args("send-keys", "-t", "%3", "Foo"),
        Args("send-keys", "Enter"),
        Args("send-keys", "-t", "main:0.1", "Enter"),
        Args("capture-pane", "-p", "-t", "%"),
        Args("capture-pane", "-p", "-t", ""),
        Args("paste-buffer", "-b", "other-buffer", "-t", "%3"),
        Args("load-buffer", "-b", "other-buffer", "-"),
        Args("load-buffer", "-b", "sindri-paste", "-"),   // the old shared buffer: every paste has its own now
        Args("paste-buffer", "-p", "-d", "-b", "sindri-paste", "-t", "%3"),
        Args("load-buffer", "-b", "sindri-paste-0123456789AB", "-"),
        Args("delete-buffer"),   // with no name tmux deletes the newest buffer, which can be the owner's
        Args("delete-buffer", "-b", "other-buffer"),
        Args("delete-buffer", "-b", "sindri-paste"),
        Args("delete-buffer", "-b", "sindri-paste-0123456789ab", "-a"),
        Args("paste-buffer", "-b", "sindri-paste-0123456789abc", "-t", "%3"),
        Args(),
    ];

    public static TheoryData<string[]> LiveScreenAccepts =>
    [
        Args("copy-mode", "-q", "-t", "%3"),
        Args("if-shell", "-F", "-t", "%3", "#{pane_in_mode}", "", "send-keys -t %3 Up"),
        Args("if-shell", "-F", "-t", "%3", "#{pane_in_mode}", "", "send-keys -t %3 -H 1b 5b 41"),
    ];

    public static TheoryData<string[]> LiveScreenRefuses =>
    [
        Args("copy-mode", "-u", "-t", "%3"),
        Args("if-shell", "-t", "%3", "true", "kill-server"),
        Args("if-shell", "-F", "-t", "%3", "#{pane_in_mode}", "", "kill-server"),
        Args("if-shell", "-F", "-t", "%3", "#{pane_in_mode}", "kill-server", "send-keys -t %3 Up"),
        Args("if-shell", "-F", "-t", "%3", "#{pane_in_mode}", "", "send-keys -t %4 Up"),
        Args("if-shell", "-F", "-t", "%3", "#{pane_in_mode}", "", "send-keys -t %3 -l -- x"),
        Args("if-shell", "-F", "-t", "%3", "#{pane_in_mode}", "", "send-keys -t %3 Up ; kill-server"),
        Args("if-shell", "-F", "-t", "%3", "#(id)", "", "send-keys -t %3 Up"),
    ];

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(LiveScreenAccepts))]
    public void Both_lists_take_the_calls_about_a_scrolled_up_pane(string[] args)
    {
        Assert.True(TmuxAllowlist.Check(TmuxList.Foreign, args).IsSuccess);
        Assert.True(TmuxAllowlist.Check(TmuxList.Launch, args).IsSuccess);
    }

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(LiveScreenRefuses))]
    public void Neither_list_takes_any_other_form_of_them(string[] args)
    {
        Assert.True(TmuxAllowlist.Check(TmuxList.Foreign, args).IsError);
        Assert.True(TmuxAllowlist.Check(TmuxList.Launch, args).IsError);
    }

    public static TheoryData<string[]> LaunchAccepts =>
    [
        Args("capture-pane", "-e", "-p", "-t", "%3"),
        Args("send-keys", "-t", "%3", "-l", "--", "hi"),
        Args("new-session", "-d", "-s", Session, "-x", "120", "-y", "40", "-c", "/work/demo", "--", "claude", "--model", "x"),
        Args("new-session", "-d", "-s", Session, "-c", "/work/demo", "sh", "/tmp/launch/run.sh"),
        Args("set-option", "-t", Session, "remain-on-exit", "on"),
        Args("set-option", "-w", "-t", Session, "window-size", "latest"),
        Args("resize-window", "-t", Session, "-x", "100", "-y", "30"),
        Args("has-session", "-t", "=" + Session),
        Args("list-sessions", "-F", "#{session_name}"),
        Args("list-panes", "-a", "-F", "#{pane_id}"),
        Args("kill-session", "-t", Session),
        Args("kill-session", "-t", "=" + Session),
    ];

    public static TheoryData<string[]> LaunchRefuses =>
    [
        Args("attach"),
        Args("attach-session", "-t", Session),
        Args("copy-mode", "-t", "%3"),
        Args("kill-server"),
        Args("kill-session", "-t", "main"),
        Args("kill-session", "-t", "sindri-"),
        Args("kill-session", "-t", "sindri-ab"),
        Args("kill-session", "-t", "sindri-UPPERCASE1"),
        Args("kill-session", "-t", "=snd-k3j9x0a1"),
        Args("kill-session", "-t", "sindri-k3j9 x0a1"),
        Args("kill-session", "-t", "%3"),
        Args("kill-session", "-t", "xsindri-k3j9x0a1"),
        Args("kill-session"),
        Args("kill-pane", "-t", "%3"),
        Args("kill-window", "-t", Session),
        Args("set-option", "-g", "status", "off"),
        Args("set-option", "-t", Session, "mouse", "on"),
        Args("set-option", "-w", "-t", "main", "window-size", "latest"),
        Args("set-option", "-w", "-t", Session, "window-size", "manual"),
        Args("select-window", "-t", Session),
        Args("send-keys", "-t", "%3", "F13"),
        Args("resize-window", "-t", "main", "-x", "100", "-y", "30"),
        Args("new-session", "-s", Session),
        Args("send-keys", "-t", "main:0", "Enter"),
        Args(),
    ];

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(ForeignAccepts))]
    public void The_foreign_list_takes(string[] args) => AssertTaken(TmuxList.Foreign, args);

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(ForeignRefuses))]
    public void The_foreign_list_refuses(string[] args) => AssertRefused(TmuxList.Foreign, args);

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(LaunchAccepts))]
    public void The_launch_list_takes(string[] args) => AssertTaken(TmuxList.Launch, args);

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(LaunchRefuses))]
    public void The_launch_list_refuses(string[] args) => AssertRefused(TmuxList.Launch, args);

    [Fact, Trait("Lane", "unit")]
    public void The_foreign_list_is_not_the_launch_list()
    {
        AssertRefused(TmuxList.Foreign, Args("resize-window", "-t", Session, "-x", "100", "-y", "30"));
        AssertTaken(TmuxList.Launch, Args("resize-window", "-t", Session, "-x", "100", "-y", "30"));
    }

    private static void AssertTaken(TmuxList list, string[] args)
    {
        var checkedCall = TmuxAllowlist.Check(list, args);

        Assert.True(checkedCall.IsSuccess, checkedCall.IsError ? checkedCall.Error.Message : null);
    }

    private static void AssertRefused(TmuxList list, string[] args)
    {
        var checkedCall = TmuxAllowlist.Check(list, args);

        Assert.True(checkedCall.IsError, "allowed: " + string.Join(' ', args));
    }
}
