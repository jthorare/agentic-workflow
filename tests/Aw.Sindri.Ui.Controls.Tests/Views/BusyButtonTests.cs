using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Views.Controls;
using Aw.Sindri.Ui.Views.Icons;
using static Aw.Sindri.Ui.Controls.Tests.Views.ButtonProbe;

namespace Aw.Sindri.Ui.Controls.Tests.Views;

/// <summary>A button at work (#6076): its look, its name, and that no way of pressing it starts the work again.</summary>
[Lane(TestLane.Integration)]
public sealed class BusyButtonTests
{
    [Theory]
    [InlineData("main")]
    [InlineData("plain")]
    [InlineData("icon")]
    public async Task A_busy_button_shows_the_spinner_keeps_its_width_and_comes_back(string kind) => await OnUi(() =>
    {
        var (window, button) = Show(new BusyButton { Content = "Save" }, kind);
        var width = button.Bounds.Width;
        var x = Words(button).TranslatePoint(default, button)!.Value.X;
        var spinner = Part<StateIcon>(button, "PART_Spinner");
        Assert.False(spinner.IsVisible);
        Assert.False(spinner.Spins);

        button.IsBusy = true;
        window.UpdateLayout();

        Assert.True(spinner.IsVisible);
        Assert.True(spinner.Spins);
        Assert.Equal(width, button.Bounds.Width);
        Assert.True(Math.Abs(Words(button).TranslatePoint(default, button)!.Value.X - x) <= 3, "the words jump");
        if (!string.Equals(kind, "icon", StringComparison.Ordinal))
        {
            Assert.True(spinner.TranslatePoint(default, button)!.Value.X + spinner.Bounds.Width < Words(button).TranslatePoint(default, button)!.Value.X, "the spinner touches the words");
        }

        button.IsBusy = false;
        window.UpdateLayout();

        Assert.False(spinner.IsVisible);
        Assert.False(spinner.Spins);
        Assert.Equal(x, Words(button).TranslatePoint(default, button)!.Value.X);
        return true;
    });

    [Fact]
    public async Task A_screen_reader_hears_busy_in_the_name() => await OnUi(() =>
    {
        var (_, button) = Show(new BusyButton { Content = "Send" }, "main");
        Assert.Equal("Send", Name(button));
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(button));
        var peer = ControlAutomationPeer.CreatePeerForElement(button);
        var changes = new List<object?>();
        peer.PropertyChanged += (_, e) =>
        {
            if (e.Property == AutomationElementIdentifiers.NameProperty)
            {
                changes.Add(e.NewValue);
            }
        };

        button.IsBusy = true;
        Assert.Equal("Send, busy", Name(button));
        button.IsBusy = false;
        Assert.Equal("Send", Name(button));

        Assert.Equal(["Send, busy", "Send"], changes);
        return true;
    });

    [Fact]
    public async Task A_busy_button_takes_no_press_by_key_pointer_command_or_automation() => await OnUi(() =>
    {
        var runs = 0;
        var (window, button) = Show(new BusyButton { Content = "Save" }, "main");
        button.Command = new Run(() => runs++);
        Assert.True(button.Focus(NavigationMethod.Tab));

        PressEveryWay(window, button);
        Assert.Equal(3, runs);

        button.IsBusy = true;
        PressEveryWay(window, button);

        Assert.Equal(3, runs);
        Assert.True(button.IsFocused);
        button.IsBusy = false;
        PressEveryWay(window, button);
        Assert.Equal(6, runs);
        return true;
    });

    [Fact]
    public async Task A_busy_button_runs_no_command_from_its_hot_key_and_gets_the_hot_key_back() => await OnUi(() =>
    {
        var runs = 0;
        var gesture = new KeyGesture(Key.S, KeyModifiers.Control);
        var (window, button) = Show(new BusyButton { Content = "Save", Command = new Run(() => runs++), HotKey = gesture }, "main");

        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(1, runs);
        button.IsBusy = true;
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(1, runs);
        button.IsBusy = false;
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(2, runs);

        button.IsBusy = true;
        button.HotKey = new KeyGesture(Key.D, KeyModifiers.Control);
        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.Control);
        Assert.Equal(2, runs);
        button.IsBusy = false;
        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.Control);
        Assert.Equal(3, runs);

        // Removed while busy, it stays removed.
        button.IsBusy = true;
        button.HotKey = null;
        button.IsBusy = false;
        Assert.Null(button.HotKey);
        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.Control);
        Assert.Equal(3, runs);
        return true;
    });

    // Enter, a click in the middle, and the automation peer's Invoke.
    private static void PressEveryWay(Window window, Button button)
    {
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        var middle = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        ControlAutomationPeer.CreatePeerForElement(button).GetProvider<IInvokeProvider>()!.Invoke();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private sealed class Run(Action run) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => run();
    }
}
