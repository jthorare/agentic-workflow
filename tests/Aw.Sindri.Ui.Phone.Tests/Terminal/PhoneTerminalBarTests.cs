using System.Globalization;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>The row above the phone's terminal: its buttons' words sit in the middle, and a problem gets the width.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneTerminalBarTests
{
    private const int Closed = 381;

    [Fact]
    public Task Type_and_Fit_have_their_words_in_the_middle() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalBarTests).Assembly).Dispatch(
        () =>
        {
            var terminals = new FakeTerminals();
            _ = terminals.Add();   // a link that stays open: the buttons show only while the stream runs
            using var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
            var window = Show(terminal);
            var buttons = window.GetVisualDescendants().OfType<Button>().Where(static b => Face(b) is { } face && (string.Equals(face, "Type", StringComparison.Ordinal) || string.Equals(face, "Fit to phone", StringComparison.Ordinal))).ToList();
            Assert.Equal(2, buttons.Count);
            foreach (var button in buttons)
            {
                InTheMiddle(button, most: 1);
            }

            window.Close();
            return Task.CompletedTask;
        },
        TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task Every_button_has_its_words_in_the_middle(double text) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalBarTests).Assembly).Dispatch(
        async () =>
        {
            PhoneTextScale.Apply(Application.Current!.Resources, text);
            try
            {
                var terminals = new FakeTerminals();
                var link = terminals.Add();
                using var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
                var window = Show(terminal);
                link.Say("""{"t":"frame","seq":1,"rows":["older"],"cursor":{"x":0,"y":0},"w":40,"h":1,"back":3,"hist":3,"inMode":0,"alt":0,"dead":0}""");
                await Until(() => Words(window).Exists(static b => string.Equals(Face(b), "Latest", StringComparison.Ordinal)));
                _ = window.GetVisualDescendants().OfType<TextBox>().Single().Focus();
                window.KeyTextInput("one\ntwo\n");   // two lines: the question's buttons show too
                Dispatcher.UIThread.RunJobs();

                var buttons = Words(window);
                string[] all = ["Cancel", "Ctrl", "Esc", "Fit to phone", "Hide keyboard", "Latest", "Paste", "Paste", "Tab", "\u2190", "\u2191", "\u2192", "\u2193"];
                Assert.Equal(all, buttons.Select(Face).Order(StringComparer.Ordinal), StringComparer.Ordinal);
                Assert.All(buttons, static b => InTheMiddle(b, most: 2));
                window.Close();
            }
            finally
            {
                PhoneTextScale.Apply(Application.Current!.Resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);

    [Fact]
    public Task A_problem_takes_the_width_beside_Retry() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalBarTests).Assembly).Dispatch(
        async () =>
        {
            using var terminal = new PhoneTerminal(RemoteSindri.Terminals(new Locked(), ComputerId.Create("studio").Value), static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
            var window = Show(terminal);
            await terminal.Streaming;
            Dispatcher.UIThread.RunJobs();

            var problem = window.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.Text is { } text && text.Contains("keychain is locked", StringComparison.Ordinal));
            Assert.True(problem.Bounds.Width >= Closed * 2 / 3, string.Create(CultureInfo.InvariantCulture, $"the message is {problem.Bounds.Width} wide"));
            Assert.True(problem.TranslatePoint(default, window)!.Value.Y >= 8, "the message touches the top edge");
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    // why: the row's text stops growing at twice its size, so that the terminal under it stays; iOS's largest text is 53 points where 17 is the default
    [Theory]
    [InlineData(1, 14, 4017, "didn't answer", "Try again")]
    [InlineData(53d / 17, 28, 4017, "didn't answer", "Try again")]
    [InlineData(1, 14, 4999, "The live view stopped.", "Try again")]
    [InlineData(53d / 17, 28, 4999, "The live view stopped.", "Try again")]
    public Task The_row_s_sentence_and_button_grow_to_twice_their_size_and_no_word_is_cut(double text, double size, int close, string sentence, string label) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalBarTests).Assembly).Dispatch(
        async () =>
        {
            PhoneTextScale.Apply(Application.Current!.Resources, text);
            try
            {
                var terminals = new FakeTerminals();
                _ = terminals.Add(closeCode: close);
                using var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
                var window = Show(terminal);
                await Until(() => Words(window).Exists(b => string.Equals(Face(b), label, StringComparison.Ordinal)));
                var button = Words(window).Single(b => string.Equals(Face(b), label, StringComparison.Ordinal));
                var words = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text is { } said && said.Contains(sentence, StringComparison.Ordinal));

                Assert.Equal((size, size), (words.FontSize, button.FontSize));
                Lines.NoWordIsCut(words);
                var (saidAt, pressedAt) = (words.TranslatePoint(default, window)!.Value, button.TranslatePoint(default, window)!.Value);
                Assert.True(pressedAt.Y >= saidAt.Y + words.Bounds.Height || words.Bounds.Width >= 7 * size, $"the sentence has {words.Bounds.Width.ToString(CultureInfo.InvariantCulture)} of width beside the button");
                Assert.True(button.Bounds.Height >= 44 && pressedAt.X + button.Bounds.Width <= Closed, $"the button is {button.Bounds.Size} at {pressedAt}");
                window.Close();
            }
            finally
            {
                PhoneTextScale.Apply(Application.Current!.Resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);

    public static MatrixTheoryData<int, double, bool> Rows => new([381, 866], [1, 33d / 17, 40d / 17, 53d / 17], [false, true]);

    // why: every mix of what the row can hold, set on the row itself, since the stream shows only some of them
    [Theory]
    [MemberData(nameof(Rows))]
    public Task Every_button_of_the_row_lies_inside_it_and_covers_no_other(int width, double text, bool said) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalBarTests).Assembly).Dispatch(
        async () =>
        {
            PhoneTextScale.Apply(Application.Current!.Resources, text);
            try
            {
                var terminals = new FakeTerminals();
                var link = terminals.Add();
                using var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
                var window = Show(terminal);
                window.Width = width;
                link.Say(FakeTerminals.Frame);
                var row = terminal.View;
                var strip = window.GetVisualDescendants().OfType<BesideOrUnder>().Single(static b => b.Children[1] is Button);   // what is said, over the terminal; the paste question is one too
                var (sentence, retry) = ((TextBlock)strip.Children[0], strip.Children[1]);
                var type = window.GetVisualDescendants().OfType<Button>().Single(static b => b.Content is Panel && b.Parent is WrapPanel);
                var held = ((Panel)type.Parent!).Children;
                await Until(() => !sentence.IsVisible && held.Where(static b => b.IsVisible).Take(3).Count() == 2);   // the picture is live
                (sentence.Text, sentence.IsVisible) = (said ? "Your computer didn't answer in time." : null, said);
                Every(row, strip, sentence, said, [retry, .. held]);

                window.Close();
            }
            finally
            {
                PhoneTextScale.Apply(Application.Current!.Resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);

    private static void Every(Control row, Control strip, TextBlock sentence, bool said, List<Control> all)
    {
        var (retry, type) = (all[0], all[1]);
        for (var shown = 0; shown < 1 << all.Count; shown++)
        {
            for (var i = 0; i < all.Count; i++)
            {
                all[i].IsVisible = (shown & (1 << i)) != 0;
            }

            // why: the terminal shows the buttons' row and the words' strip only while something is in them
            ((Control)strip.Parent!).IsVisible = said || retry.IsVisible;
            ((Control)type.Parent!).IsVisible = all.Skip(1).Any(static b => b.IsVisible);
            Dispatcher.UIThread.RunJobs();
            AssertInside(row, sentence, [.. all.Where(static b => b.IsVisible)]);
            AssertInStrip(row, (Control)strip.Parent!, sentence, retry, (Control)type.Parent!);
        }
    }

    // the words and "Try again" lie inside their strip, and the strip covers no button of the row
    private static void AssertInStrip(Control view, Control strip, TextBlock sentence, Control retry, Control buttons)
    {
        Rect Area(Control c) => new(c.TranslatePoint(default, view)!.Value, c.Bounds.Size);
        foreach (var inside in new[] { sentence, retry }.Where(static c => c.IsVisible))
        {
            Assert.True(Area(strip).Inflate(0.5).Contains(Area(inside)), $"{inside} is at {Area(inside)}, the strip at {Area(strip)}");
        }

        Assert.False(strip.IsVisible && buttons.IsVisible && Area(strip).Deflate(0.5).Intersects(Area(buttons)), $"the strip at {Area(strip)} covers the buttons at {Area(buttons)}");
    }

    // 16 is the margin the sentence has at each side. At the right, the last button brings its own: "Type" has 8, for the "Fit to phone" that follows it.
    private static void AssertInside(Control row, TextBlock sentence, List<Control> buttons)
    {
        var areas = buttons.ConvertAll(b => new Rect(b.TranslatePoint(default, row)!.Value, b.Bounds.Size));
        var right = buttons.Count > 0 ? buttons[^1].Margin.Right : 16;
        var inside = new Rect(16, 0, row.Bounds.Width - 16 - right, row.Bounds.Height).Inflate(0.5);
        for (var i = 0; i < areas.Count; i++)
        {
            var at = $"{((Button)buttons[i]).Content} is at {areas[i]} in {row.Bounds.Size}";
            Assert.True(inside.Contains(areas[i]), at);
            Assert.True(areas[i].Height >= 44, at);
            Assert.All(areas.Skip(i + 1), other => Assert.False(areas[i].Deflate(0.5).Intersects(other), at));
            if (sentence.IsVisible)
            {
                Assert.False(new Rect(sentence.TranslatePoint(default, row)!.Value, sentence.Bounds.Size).Deflate(0.5).Intersects(areas[i]), at);
            }
        }
    }

    private static List<Button> Words(Window window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && (b.Content is string || b.Content is Panel))];

    // The words a person reads on it: the keyboard's button holds both of its own and shows one.
    private static string Face(Button button) => button.Content as string ?? Shown(button).Text!;

    private static TextBlock Shown(Button button) => button.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.Opacity > 0);

    // Measures the text as it is drawn. The TextBlock's own box can fill the button, with the text at its top.
    private static void InTheMiddle(Button button, double most)
    {
        var words = Shown(button);
        var text = words.TextLayout.HitTestTextRange(0, Face(button).Length).Aggregate(static (all, part) => all.Union(part));
        var drawn = new Rect(words.TranslatePoint(text.Position + new Point(words.Padding.Left, words.Padding.Top), button)!.Value, text.Size);
        var (x, y) = (drawn.Center.X - (button.Bounds.Width / 2), drawn.Center.Y - (button.Bounds.Height / 2));
        Assert.True(Math.Abs(x) <= most && Math.Abs(y) <= most, string.Create(CultureInfo.InvariantCulture, $"\"{Face(button)}\" is {x:0.0} right of and {y:0.0} below the middle"));
        Assert.True(text.Width <= words.Bounds.Width + 0.5 && text.Height <= words.Bounds.Height + 0.5, $"\"{Face(button)}\" is cut off by its own box");
        Assert.True(new Rect(button.Bounds.Size).Inflate(0.5).Contains(drawn), $"\"{Face(button)}\" is cut off by the button");
    }

    private static async Task Until(Func<bool> seen)
    {
        for (var i = 0; i < 500 && !seen(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(seen(), "it never showed");
    }

    private static Window Show(PhoneTerminal terminal)
    {
        var window = new Window { Width = Closed, Height = 678, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private sealed class Locked : ILinkSecrets
    {
        public ValueTask<StoredLink> Load(ComputerId computer, CancellationToken cancellationToken) =>
            ValueTask.FromException<StoredLink>(new CryptographicException("The keychain is locked."));

        public ValueTask Save(ComputerId computer, StoredLink stored, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask Remove(ComputerId computer, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }
}
