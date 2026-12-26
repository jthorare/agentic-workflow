using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>The terminal's buttons at the phone's text sizes: they grow, stay as big as a finger and keep their words whole.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneTerminalSizeTests
{
    private const double Largest = 53d / 17;
    private static readonly string[] _keys = ["Esc", "Tab", "Ctrl", "\u2190", "\u2191", "\u2193", "\u2192", "Paste"];

    private static readonly string[] _names = ["Esc", "Tab", "Ctrl", "Left", "Up", "Down", "Right", "Paste"];

    private const string Older = """{"t":"frame","seq":1,"rows":["older"],"cursor":{"x":0,"y":0},"w":40,"h":1,"back":3,"hist":3,"inMode":0,"alt":0,"dead":0}""";

    [Theory]
    [InlineData(1, 14)]
    [InlineData(1.5, 21)]
    public Task Every_button_grows_with_the_phone_s_text(double text, double size) => OnUi(text, async () =>
    {
        var (terminal, window) = await Full(381, 678);
        using var shown = terminal;

        var buttons = Shown(window);
        string[] all = ["Cancel", "Ctrl", "Esc", "Fit to phone", "Hide keyboard", "Latest", "Paste", "Paste", "Tab", "\u2190", "\u2191", "\u2192", "\u2193"];
        Assert.Equal(all, buttons.Select(Face).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.All(buttons, b => Assert.Equal((Face(b), size), (Face(b), Words(b).FontSize)));
        window.Close();
    });

    [Theory]
    [InlineData("closed", 381, 678, 1, 14)]
    [InlineData("closed-large", 381, 678, 1.5, 21)]
    [InlineData("closed-largest", 381, 678, Largest, 28)]
    [InlineData("open", 866, 669, 1, 14)]
    [InlineData("open-large", 866, 669, 1.5, 21)]
    public Task Every_key_is_as_big_as_a_finger_keeps_its_word_and_can_be_reached(string name, int width, int height, double text, double size) => OnUi(text, async () =>
    {
        var (terminal, window) = await Full(width, height);
        using var shown = terminal;
        FrameFile.Save(window, "phone-terminal-buttons-" + name);

        var keys = KeyBar(window);
        Assert.Equal(_keys, keys.Select(Face), StringComparer.Ordinal);
        foreach (var key in keys)
        {
            var words = Words(key);
            Assert.Equal(size, words.FontSize);
            Assert.True(key.Bounds.Width >= 44 && key.Bounds.Height >= 44, $"\"{Face(key)}\" is {key.Bounds.Size}");
            Assert.True(words.TextLayout.TextLines.Count == 1 && words.TextLayout.Width <= key.Bounds.Width + 0.5, $"\"{Face(key)}\" is cut");
            key.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            var at = new Rect(key.TranslatePoint(default, window)!.Value, key.Bounds.Size);
            Assert.True(at.Left >= -0.5 && at.Right <= width + 0.5, $"\"{Face(key)}\" can't be reached: {at}");
        }

        window.Close();
    });

    [Theory]
    [InlineData(381)]
    [InlineData(866)]
    public Task At_the_default_size_the_keys_share_the_whole_width(int width) => OnUi(1, async () =>
    {
        var (terminal, window) = await Full(width, 678);
        using var shown = terminal;

        var keys = KeyBar(window);
        var (first, last) = (keys[0].TranslatePoint(default, window)!.Value.X, keys[^1].TranslatePoint(new Point(keys[^1].Bounds.Width, 0), window)!.Value.X);
        Assert.True(first <= 2 && last >= width - 2 && last <= width, string.Create(CultureInfo.InvariantCulture, $"the keys span {first} to {last}"));
        Assert.True(keys.Max(static k => k.Bounds.Width) - keys.Min(static k => k.Bounds.Width) <= 1, "the keys differ in width");
        window.Close();
    });

    // A picture that is live, shows older lines and has the paste question open: every button the terminal has.
    private static async Task<(PhoneTerminal Terminal, Window Window)> Full(int width, int height)
    {
        var terminals = new FakeTerminals();
        var link = terminals.Add();
        var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
        var window = new Window { Width = width, Height = height, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        link.Say(Older);
        await Until(() => Shown(window).Exists(static b => string.Equals(Face(b), "Latest", StringComparison.Ordinal)));
        _ = window.GetVisualDescendants().OfType<TextBox>().Single().Focus();
        window.KeyTextInput("one\ntwo\n");
        Dispatcher.UIThread.RunJobs();
        return (terminal, window);
    }

    private static List<Button> Shown(Window window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && (b.Content is string || b.Content is Panel))];

    // The key bar's eight, in the order they are drawn. The paste question has a "Paste" of its own.
    private static List<Button> KeyBar(Window window) =>
        [.. Shown(window).Where(static b => _names.Contains(Avalonia.Automation.AutomationProperties.GetName(b), StringComparer.Ordinal))];

    private static TextBlock Words(Button button) => button.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.Opacity > 0);

    private static string Face(Button button) => button.Content as string ?? Words(button).Text!;

    private static async Task Until(Func<bool> seen)
    {
        for (var i = 0; i < 500 && !seen(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.True(seen(), "it never showed");
    }

    private static Task<bool> OnUi(double text, Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalSizeTests).Assembly).Dispatch(
        async () =>
        {
            PhoneTextScale.Apply(Application.Current!.Resources, text);
            try
            {
                await body();
            }
            finally
            {
                PhoneTextScale.Apply(Application.Current!.Resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);
}
