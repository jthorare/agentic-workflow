using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>VoiceOver gets no state of a switch or a button that stays on from Avalonia on iOS, so each one's name ends with it.</summary>
[Trait("Lane", "integration")]
public sealed class SpokenSwitchTests
{
    private const string Key = "Also remove this phone's key from the computer";

    public static TheoryData<string> Screens => new(PhoneFixtures.Names);

    [Theory]
    [MemberData(nameof(Screens))]
    public Task Every_switch_and_every_button_that_stays_on_says_whether_it_is_on(string name) => OnUi(() =>
    {
        var window = Open(PhoneFixtures.Make(name));

        // why: a switch is a ToggleButton too, as are a check box and a radio button, so a new one of any kind is held to this.
        // An Expander's header ("Move to") is left out: it says nothing of on or off, and its open or closed state is not spoken yet.
        foreach (var knob in window.GetVisualDescendants().OfType<ToggleButton>().Where(static b => b.IsEffectivelyVisible && b.TemplatedParent is not Expander))
        {
            Assert.EndsWith(knob.IsChecked is true ? ", on" : ", off", Name(knob), StringComparison.Ordinal);
        }

        window.Close();
    });

    [Theory]
    [MemberData(nameof(Screens))]
    public Task Every_button_that_shows_it_is_picked_says_so(string name) => OnUi(() =>
    {
        var window = Open(PhoneFixtures.Make(name));

        foreach (var button in window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && LooksPicked(b)))
        {
            Assert.EndsWith(", selected", Name(button), StringComparison.Ordinal);
        }

        window.Close();
    });

    [Theory]
    [InlineData("L3-lock-settings", "Lock Sindri, on", "Lock Sindri")]
    [InlineData("11-remove", Key + ", on", Key)]
    [InlineData("L4-notifications", "Notifications from studio-mac, on", "studio-mac")]
    [InlineData("L4-notifications", "Notifications from build-box, off", "build-box")]
    public Task A_switch_says_what_it_is_for_and_the_label_beside_it_is_not_said_too(string name, string spoken, string words) => OnUi(() =>
    {
        var window = Open(PhoneFixtures.Make(name));

        Assert.Contains(spoken, Switches(window).Select(Name));

        var label = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, words, StringComparison.Ordinal));
        Assert.False(ControlAutomationPeer.CreatePeerForElement(label).IsControlElement());
        window.Close();
    });

    [Fact]
    public Task A_switch_that_is_turned_tells_its_new_name() => OnUi(static () =>
    {
        var page = Assert.IsType<RemoveComputerViewModel>(PhoneFixtures.Make("11-remove"));
        var window = Open(page);
        var peer = ControlAutomationPeer.CreatePeerForElement(Assert.Single(Switches(window)));
        var told = new List<object?>();
        peer.PropertyChanged += (_, e) => told.Add(e.NewValue);

        page.AlsoKey = false;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(Key + ", off", peer.GetName());
        Assert.Contains(Key + ", off", told);
        window.Close();
    });

    private static List<ToggleSwitch> Switches(Window window) =>
        [.. window.GetVisualDescendants().OfType<ToggleSwitch>().Where(static s => s.IsEffectivelyVisible)];

    // the three ways a button is drawn as the picked one: the "on" look, the filled pill, and the check mark of a list
    private static bool LooksPicked(Button button) =>
        button.Classes.Contains("on")
        || (button.Classes.Contains("pill") && button.Classes.Contains("primary"))
        || button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Any(static p => p.IsEffectivelyVisible && p.Classes.Contains("chosen"));

    private static string Name(Control control) => ControlAutomationPeer.CreatePeerForElement(control).GetName() ?? string.Empty;

    private static Window Open(object model)
    {
        var view = new PhoneView();
        view.Slot.Content = model;
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Task OnUi(Action body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SpokenSwitchTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
