using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Controls.Tests.Views;

/// <summary>Shows one button of a kind in a window and reads what is drawn and read out.</summary>
internal static class ButtonProbe
{
    // The windows the running test opened. Only the UI thread touches it.
    private static readonly List<Window> _open = [];

    public static Task<T> OnUi<T>(Func<T> body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ButtonProbe).Assembly).Dispatch(
            () =>
            {
                try
                {
                    return body();
                }
                finally
                {
                    CloseAll();
                }
            },
            TestContext.Current.CancellationToken);

    /// <summary>Shows <paramref name="button"/> with the classes of <paramref name="kind"/> (space separated).</summary>
    public static (Window Window, T Button) Show<T>(T button, string kind)
        where T : Button
    {
        foreach (var name in kind.Split(' '))
        {
            button.Classes.Add(name);
        }

        button.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        button.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
        var window = new Window { Content = button, Width = 400, Height = 200 };
        window.Closed += (_, _) => _open.Remove(window);
        _open.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, button);
    }

    // Also after a failed assert: a layout left queued runs at the session's teardown, without fonts, and its error hides the failure.
    private static void CloseAll()
    {
        foreach (var window in _open.ToArray())
        {
            window.UpdateLayout();
            window.Close();
        }

        Dispatcher.UIThread.RunJobs();
    }

    public static T Part<T>(Button button, string name)
        where T : Control =>
        button.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    public static Color Fill(Button button) => Solid(Part<Border>(button, "PART_Face").Background);

    public static TextBlock Words(Button button) =>
        Part<ContentPresenter>(button, "PART_ContentPresenter").GetVisualDescendants().OfType<TextBlock>().First();

    public static Color Ink(Button button) => Solid(Words(button).Foreground);

    public static Color Solid(IBrush? brush) => ((ISolidColorBrush)brush!).Color;

    public static string Name(Button button) => ControlAutomationPeer.CreatePeerForElement(button).GetName();

    public static string Hex(Color color) => $"#{color.R:x2}{color.G:x2}{color.B:x2}";
}
