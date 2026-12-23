using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class ShownPageTests
{
    private readonly Page _first = new();
    private readonly Page _second = new();
    private Action<PhonePage>? _show;

    [Fact]
    public void Only_the_page_that_is_seen_and_live_is_on()
    {
        var home = Home();
        Assert.Empty(_first.Told);

        home.Follow(LinkState.Connected(7415));
        home.Tab = "Second";
        home.Away(away: true);
        home.Away(away: false);
        home.Follow(LinkState.Reconnecting(1));

        Assert.Equal([true, false], _first.Told);
        Assert.Equal([true, false, true, false], _second.Told);
    }

    [Fact]
    public void A_sheet_turns_the_tab_under_it_off_and_is_disposed_when_it_is_closed()
    {
        using var sheet = new Closable();
        var home = Home();
        home.Follow(LinkState.Connected(7415));

        _show!(new PhonePage("Terminal", sheet, static () => new object()));
        home.CloseSheet.Execute(parameter: null);

        Assert.Equal([true, false, true], _first.Told);
        Assert.Equal([true, false], sheet.Told);
        Assert.True(sheet.Disposed);
    }

    private HomeViewModel Home() => new(
        new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev"),
        static () => Task.CompletedTask,
        static () => { },
        show =>
        {
            _show = show;
            return [new PhonePage("First", _first, static () => new object()), new PhonePage("Second", _second, static () => new object())];
        });

    private class Page : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);

        public List<bool> Told { get; } = [];

        public void Shown(bool on) => Told.Add(on);
    }

    private sealed class Closable : Page, IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
