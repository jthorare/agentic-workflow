using Avalonia.Automation.Peers;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>What VoiceOver hears of the two buttons that stay on.</summary>
public sealed partial class PhoneTerminalTypingTests
{
    [Fact]
    public Task Ctrl_says_it_is_on_until_the_next_key_goes_out() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        var peer = ControlAutomationPeer.CreatePeerForElement(Named<ToggleButton>(terminal, "Ctrl"));
        var told = new List<object?>();
        peer.PropertyChanged += (_, e) => told.Add(e.NewValue);
        Assert.Equal("Ctrl, off", peer.GetName());

        Tap(terminal, "Ctrl");
        Assert.Equal("Ctrl, on", peer.GetName());

        window.KeyTextInput("c");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Ctrl, off", peer.GetName());
        Assert.Equal(["Ctrl, on", "Ctrl, off"], told.OfType<string>(), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Fit_to_phone_says_whether_it_is_on() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        var peer = ControlAutomationPeer.CreatePeerForElement(Named<ToggleButton>(terminal, "Fit to phone"));
        Assert.Equal("Fit to phone, off", peer.GetName());

        Tap(terminal, "Fit to phone");
        Assert.Equal("Fit to phone, on", peer.GetName());

        Tap(terminal, "Fit to phone");
        Assert.Equal("Fit to phone, off", peer.GetName());
        window.Close();
    });
}
