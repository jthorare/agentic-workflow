using System.Globalization;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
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
            var buttons = window.GetVisualDescendants().OfType<Button>().Where(static b => b.Content is string face && (string.Equals(face, "Type", StringComparison.Ordinal) || string.Equals(face, "Fit to phone", StringComparison.Ordinal))).ToList();
            Assert.Equal(2, buttons.Count);
            foreach (var button in buttons)
            {
                var words = button.GetVisualDescendants().OfType<TextBlock>().Single();
                var middle = words.TranslatePoint(new Point(words.Bounds.Width / 2, words.Bounds.Height / 2), button)!.Value;
                Assert.Equal(button.Bounds.Width / 2, middle.X, 1.0);
                Assert.Equal(button.Bounds.Height / 2, middle.Y, 1.0);
            }

            window.Close();
            return Task.CompletedTask;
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
