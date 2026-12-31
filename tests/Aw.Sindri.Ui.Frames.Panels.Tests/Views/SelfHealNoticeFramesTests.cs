using Avalonia.Controls;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Frames.Panels.Tests.Views;

/// <summary>
/// The System page's self-heal line as drawn (#5152): one selectable line under the headline while the status carries drafts, no box at all while it
/// carries none, and the toast over the page's bottom when a draft is written while the app is open. Each frame is saved before its check.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class SelfHealNoticeFramesTests : FrameHost
{
    private const string Folder = "/home/owner/.agentic-workflow/self-heal/drafts";

    private static readonly DateTimeOffset _newest = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private async Task<(Window Window, ShellViewModel Shell)> Shown(SelfHealView? drafts)
    {
        Server.Current = A.Status() with { SelfHeal = drafts };
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.System);
        await Until(window, () => Visible(window, "SystemCards"), "the System page never drew its cards");
        return (window, shell);
    }

    [Fact]
    public Task No_draft_draws_no_box() => OnUi(async () =>
    {
        var (window, shell) = await Shown(drafts: null);
        FrameFile.Save(window, "self-heal-none-1280");

        Assert.False(Visible(window, "SelfHealBox"));
        Assert.False(shell.Toast.IsShown);
    });

    [Fact]
    public Task Drafts_draw_one_line_with_the_count_the_time_and_the_folder_and_no_toast() => OnUi(async () =>
    {
        var (window, shell) = await Shown(new SelfHealView(3, _newest, Folder));
        FrameFile.Save(window, "self-heal-drafts-1280");

        Assert.True(Visible(window, "SelfHealBox"));
        var line = Named<SelectableTextBlock>(window, "SelfHealLineText");
        Assert.Equal(Labels.SelfHealDrafts(3, _newest, Folder), line.Text);
        Assert.True(line.Bounds.Width > 0 && line.Bounds.Width <= Named<Control>(window, "SelfHealBox").Bounds.Width, "the line is not laid out inside its box");
        Assert.False(shell.Toast.IsShown);
    });

    [Fact]
    public Task An_unreadable_folder_draws_the_line_that_says_so() => OnUi(async () =>
    {
        var (window, _) = await Shown(new SelfHealView(0, NewestAt: null, Folder, Unreadable: true));
        FrameFile.Save(window, "self-heal-unreadable-1280");

        Assert.Equal(Labels.SelfHealUnreadable(Folder), Named<SelectableTextBlock>(window, "SelfHealLineText").Text);
    });

    [Fact]
    public Task A_draft_written_while_the_app_is_open_draws_the_line_and_the_toast() => OnUi(async () =>
    {
        var (window, shell) = await Shown(drafts: null);

        Server.Current = A.Status() with { SelfHeal = new SelfHealView(1, Clock.GetUtcNow().AddMinutes(1), Folder) };
        await shell.Health.Refresh(Token);
        await Until(window, () => Visible(window, "SelfHealBox") && shell.Toast.IsShown, "the new draft drew no line or no toast");
        FrameFile.Save(window, "self-heal-new-draft-toast-1280");

        Assert.Equal(Labels.SelfHealToast, shell.Toast.Text);
    });
}
