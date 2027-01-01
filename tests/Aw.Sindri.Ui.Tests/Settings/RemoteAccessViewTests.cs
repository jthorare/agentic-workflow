using System.Net;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>Settings' Remote access card under the headless platform: read on opening Settings, drawn only when Sindri serves it, and a removal asks on the page.</summary>
[Lane(TestLane.Integration)]
public sealed class RemoteAccessViewTests : FrameHost
{
    private const string Served =
        """{"enabled":true,"running":true,"listening":true,"closedReason":null,"remotePort":7411,"tunnel":"ssh -N -L 7411:127.0.0.1:7411 you@studio-mac.local","sleep":"kept-awake","devices":[{"id":"dev_1","name":"Example phone","pairedAt":"2026-01-01T09:00:00Z","lastSeenAt":"2026-01-01T11:00:00Z","expiresAt":"2099-01-01T00:00:00Z","revokedAt":null}]}""";

    [Fact]
    public async Task Opening_Settings_shows_the_card_and_Remove_asks_before_it_revokes() => await OnUi(async () =>
    {
        Server.RemoteAnswer = new RouteAnswer(HttpStatusCode.OK, Served);
        var (_, shell) = await Connected();
        shell.GoTo(PageId.Settings);
        using var settings = Page(shell.RemoteAccess);
        var window = Show(settings);
        await Until(window, () => shell.RemoteAccess.IsAvailable, "the card was never read");

        Assert.True(Visible(window, "RemoteAccessSettingsSlot"));
        var remove = window.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Remove Example phone");
        _ = remove.Focus();
        await shell.RemoteAccess.Refresh(TestContext.Current.CancellationToken);
        Settle(window);
        Assert.True(remove.IsFocused, "a re-read took the focus off Remove");

        remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.True(Named<Button>(window, "RemoteRemoveKeep").IsFocused);

        Assert.True(Visible(window, "RemoteRemoveAsk"));
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => AutomationProperties.GetName(b) == "Remove Example phone" && b.IsEffectivelyVisible);
        Assert.Empty(Server.RemoteWrites);
        Frame(window, "remote-access-ask", "remote-");

        Named<Button>(window, "RemoteRemoveKeep").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.True(remove.IsFocused);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(Named<TextBlock>(window, "RemoteStatusText")));
        Frame(window, "remote-access", "remote-");
        Assert.False(Visible(window, "RemoteRemoveAsk"));
    });

    [Fact]
    public async Task On_with_no_device_and_off_each_say_what_they_are() => await OnUi(async () =>
    {
        Server.RemoteAnswer = new RouteAnswer(HttpStatusCode.OK, Served[..Served.IndexOf("\"devices\"", StringComparison.Ordinal)] + "\"devices\":[]}");
        var (_, shell) = await Connected();
        shell.GoTo(PageId.Settings);
        using var settings = Page(shell.RemoteAccess);
        var window = Show(settings);
        await Until(window, () => shell.RemoteAccess.IsAvailable, "the card was never read");

        Assert.True(Visible(window, "RemoteNoDevices"));
        Assert.True(Visible(window, "RemoteHowTo"));
        Frame(window, "remote-access-no-device", "remote-");

        Server.RemoteAnswer = new RouteAnswer(HttpStatusCode.OK, """{"enabled":false,"running":true,"listening":false,"closedReason":null,"remotePort":7411,"tunnel":"ssh -N -L 7411:127.0.0.1:7411 you@studio-mac.local","sleep":null,"devices":[]}""");
        var toggle = Named<Button>(window, "RemoteToggle");
        _ = toggle.Focus();
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.RemoteAccess is { IsOn: false, IsBusy: false }, "the switch never answered");
        Settle(window);
        Assert.True(toggle.IsFocused, "the switch lost the keyboard");

        Assert.False(Visible(window, "RemoteHowTo"));
        Frame(window, "remote-access-off", "remote-");
    });

    [Fact]
    public async Task After_a_removal_the_page_still_says_what_locks_a_lost_phone_out() => await OnUi(async () =>
    {
        Server.RemoteAnswer = new RouteAnswer(HttpStatusCode.OK, Served);
        var (_, shell) = await Connected();
        shell.GoTo(PageId.Settings);
        using var settings = Page(shell.RemoteAccess);
        var window = Show(settings);
        await Until(window, () => shell.RemoteAccess.IsAvailable, "the card was never read");
        shell.RemoteAccess.AskRemove("dev_1");

        Server.RemoteAnswer = new RouteAnswer(HttpStatusCode.OK, Served[..Served.IndexOf("\"devices\"", StringComparison.Ordinal)] + "\"devices\":[]}");
        Settle(window);
        var confirm = Named<Button>(window, "RemoteRemoveConfirm");
        _ = confirm.Focus();
        confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.RemoteAccess is { HasNoDevices: true, IsBusy: false }, "the removal never answered");
        Settle(window);
        Assert.True(Named<Button>(window, "RemoteToggle").IsFocused, "a removal left the keyboard nowhere");

        Assert.True(Visible(window, "RemoteRemovedText"));
        Frame(window, "remote-access-removed", "remote-");
    });

    [Fact]
    public async Task On_a_Mac_the_card_says_to_switch_Remote_Login_on() => await OnUi(async () =>
    {
        Server.RemoteAnswer = new RouteAnswer(HttpStatusCode.OK, Served);
        var card = new ViewModels.Remote.RemoteAccessViewModel(() => new Uri("http://127.0.0.1:7410/"), Server, Clock, new FakeClipboard(), mac: true);
        await card.Refresh(TestContext.Current.CancellationToken);
        using var settings = Page(card);
        var window = Show(settings);

        Assert.True(Visible(window, "RemoteMacText"));
        Frame(window, "remote-access-mac", "remote-");
    });

    [Fact]
    public async Task A_Sindri_without_the_routes_draws_no_card() => await OnUi(async () =>
    {
        var (_, shell) = await Connected();
        shell.GoTo(PageId.Settings);
        using var settings = Page(shell.RemoteAccess);
        var window = Show(settings);
        Settle(window);

        Assert.False(Visible(window, "RemoteAccessSettingsSlot"));
        Frame(window, "remote-access-none", "remote-");
    });

    [Fact]
    public async Task A_refused_read_shows_the_reason_and_no_switch_or_devices() => await OnUi(async () =>
    {
        Server.RemoteAnswer = RouteAnswer.Refused("Only the owner may do this.");
        var (_, shell) = await Connected();
        shell.GoTo(PageId.Settings);
        using var settings = Page(shell.RemoteAccess);
        var window = Show(settings);
        await Until(window, () => shell.RemoteAccess.HasError, "the refusal never arrived");

        Assert.True(Visible(window, "RemoteAccessSettingsSlot"));
        Assert.True(Visible(window, "RemoteErrorText"));
        Assert.False(Visible(window, "RemoteToggle"));
        Assert.False(Visible(window, "RemoteDeviceList"));
        Frame(window, "remote-access-refused", "remote-");

        Server.RemoteAnswer = new RouteAnswer(HttpStatusCode.OK, Served);
        var retry = Named<Button>(window, "RemoteRetry");
        _ = retry.Focus();
        retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.RemoteAccess.HasStatus, "Try again never read");
        Settle(window);
        Assert.True(Named<Button>(window, "RemoteToggle").IsFocused, "Try again left the keyboard nowhere");
        Assert.False(Visible(window, "RemoteRetry"));
    });

    private static SettingsViewModel Page(ViewModels.Remote.RemoteAccessViewModel card)
    {
        var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), _ => { }) { RemoteAccess = card };
        settings.Open(SettingsSection.RemoteAccess);
        return settings;
    }

    private static Window Show(SettingsViewModel settings)
    {
        var window = new Window { Width = 900, Height = 1150, Content = new ScrollViewer { Content = new SettingsView { DataContext = settings }, Margin = new Avalonia.Thickness(24) } };
        window.Show();
        Settle(window);
        return window;
    }
}
