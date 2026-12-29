using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>VoiceOver gets no expanded state from Avalonia on iOS, so the name of the button that opens a list ends with it.</summary>
[Trait("Lane", "integration")]
public sealed class SpokenExpanderTests
{
    [Fact]
    public Task Move_to_says_whether_its_list_is_open() => OnUi(static () =>
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("6j-card-longest-title");
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // why: VoiceOver lands on the button inside the Expander's template; the Expander itself is only a group to iOS
        var button = Assert.Single(
            window.GetVisualDescendants().OfType<ToggleButton>(),
            static b => b.IsEffectivelyVisible && string.Equals(b.Name, "ExpanderHeader", StringComparison.Ordinal));
        var peer = ControlAutomationPeer.CreatePeerForElement(button);
        var told = new List<string?>();
        peer.PropertyChanged += (_, e) =>
        {
            if (e.Property == AutomationElementIdentifiers.NameProperty)
            {
                told.Add(e.NewValue as string);
            }
        };
        Assert.True(peer.IsControlElement());
        Assert.Equal("Move to, collapsed", peer.GetName());

        var tap = Assert.IsAssignableFrom<IToggleProvider>(peer);
        tap.Toggle();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Move to, expanded", peer.GetName());
        Assert.Equal("Move to, expanded", Assert.Single(told));

        told.Clear();
        tap.Toggle();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Move to, collapsed", peer.GetName());
        Assert.Equal("Move to, collapsed", Assert.Single(told));
        window.Close();
    });

    private static Task OnUi(Action body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SpokenExpanderTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
