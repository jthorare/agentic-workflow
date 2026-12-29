using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What VoiceOver gets of a text box: iOS says its name, then its text, then its help text as the hint.</summary>
[Trait("Lane", "integration")]
public sealed class SpokenBoxTests
{
    [Theory]
    [InlineData("12-session-chat", "Message the agent")]
    [InlineData("9-mate", "Message Mate")]
    [InlineData("6c-card", "Reply to the agent")]
    [InlineData("7b-needs-you-choices", "Your answer to ")]
    [InlineData("2-add-computer", "The computer's password")]
    public Task A_box_whose_name_holds_its_placeholder_has_no_hint(string fixture, string starts) => OnUi(() =>
    {
        var (window, box) = Open(fixture, starts);
        var peer = ControlAutomationPeer.CreatePeerForElement(box);
        Assert.NotNull(box.PlaceholderText);

        box.Text = string.Empty;
        Dispatcher.UIThread.RunJobs();
        var name = peer.GetName();
        Assert.StartsWith(starts, name, StringComparison.Ordinal);
        Assert.Equal(string.Empty, peer.GetHelpText());

        box.Text = "hello";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(name, peer.GetName());
        Assert.Equal(box.PasswordChar == default ? "hello" : new string(box.PasswordChar, 5), peer.GetProvider<IValueProvider>()?.Value);
        Assert.Equal(string.Empty, peer.GetHelpText());
        window.Close();
    });

    // why: these placeholders say something the name does not
    [Theory]
    [InlineData("2-add-computer", "Host", "studio-mac.local")]
    [InlineData("9-start", "Prompt", "What should it do?")]
    public Task A_placeholder_that_says_more_stays_the_hint(string fixture, string starts, string hint) => OnUi(() =>
    {
        var (window, box) = Open(fixture, starts);

        Assert.Equal(hint, ControlAutomationPeer.CreatePeerForElement(box).GetHelpText());
        window.Close();
    });

    private static (Window Window, TextBox Box) Open(string fixture, string starts)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<TextBox>().First(b => b.IsEffectivelyVisible
            && (ControlAutomationPeer.CreatePeerForElement(b).GetName() ?? string.Empty).StartsWith(starts, StringComparison.Ordinal));
        return (window, box);
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SpokenBoxTests).Assembly).Dispatch(
        () =>
        {
            body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
