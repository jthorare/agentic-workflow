using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What the Notifications page says in each state.</summary>
[Trait("Lane", "integration")]
public sealed class NoticesPageTests
{
    private const string Private = "Anyone can read these on your Lock Screen";
    private const string Blocked = "iPhone blocks notifications for Sindri";
    private const string Loading = "Checking what this iPhone allows…";
    private const string Replies = "Reply to Mate without opening Sindri";

    [Fact]
    public Task NoticesView_shows_Settings_CTA_when_denied_and_warns_when_ShowPreviews_is_Always() => Drawn(static show =>
    {
        var denied = show(Page(refused: true, open: true));
        Assert.Contains(Blocked, denied, StringComparer.Ordinal);
        Assert.Contains("Open Settings", denied, StringComparer.Ordinal);
        Assert.DoesNotContain(Private, denied, StringComparer.Ordinal);
        Assert.DoesNotContain(Replies, denied, StringComparer.Ordinal);

        var shown = show(Page(refused: false, open: true));
        Assert.Contains(Private, shown, StringComparer.Ordinal);
        Assert.Contains("Open Settings", shown, StringComparer.Ordinal);

        var hidden = show(Page(refused: false, open: false));
        Assert.DoesNotContain(Private, hidden, StringComparer.Ordinal);
        Assert.DoesNotContain("Open Settings", hidden, StringComparer.Ordinal);
        Assert.Contains(hidden, static t => t.Contains("Focus", StringComparison.Ordinal));
    });

    [Fact]
    public Task The_page_waits_for_iOS_and_offers_the_Mates_switch_only_with_the_lock_on() => Drawn(static show =>
    {
        var waiting = show(new NoticesViewModel(Nothing, static () => { }, static () => { }) { IsLoading = true });
        Assert.Contains(Loading, waiting, StringComparer.Ordinal);
        Assert.DoesNotContain("Add a computer to get notifications from it.", waiting, StringComparer.Ordinal);

        Assert.Contains(Replies, show(Page(refused: false, open: false)), StringComparer.Ordinal);
        Assert.DoesNotContain(Replies, show(Page(refused: false, open: false, lockOn: false)), StringComparer.Ordinal);
    });

    private static Task Nothing() => Task.CompletedTask;

    private static NoticesViewModel Page(bool refused, bool open, bool lockOn = true)
    {
        var page = new NoticesViewModel(Nothing, static () => { }, static () => { }) { ShowsWhenLocked = open };
        page.Choices.Show(PhoneData.New with { LockOn = lockOn });
        page.Show(refused, [new NoticeRow(ComputerId.Create("studio").Value, "studio-mac", "Off", isOn: false, new PhoneCommand(static () => { }))]);
        return page;
    }

    private static Task Drawn(Action<Func<NoticesViewModel, IReadOnlyList<string>>> look) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NoticesPageTests).Assembly).Dispatch(
        () => look(static page =>
        {
            var view = new PhoneView();
            view.Slot.Content = page;
            var window = new Window { Width = 381, Height = 678, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            IReadOnlyList<string> said = [.. window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text ?? string.Empty)];
            window.Close();
            return said;
        }),
        TestContext.Current.CancellationToken);
}
