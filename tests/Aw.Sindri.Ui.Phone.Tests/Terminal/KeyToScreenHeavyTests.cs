using System.Diagnostics;
using System.Globalization;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>A measurement, run by hand: the echo itself is checked in the unit lane by <see cref="PhoneTerminalTypingTests"/>.</summary>
[Trait("Lane", "heavy")]
public sealed class KeyToScreenHeavyTests
{
    // Not a limit: it prints what the phone itself adds between a key and the echo on screen. The network and the computer come on top.
    [Fact]
    public Task Key_to_screen_with_the_fake() => PhoneTerminalTypingTests.OnUi(async () =>
    {
        var terminals = new FakeTerminals();
        var link = terminals.Add();
        using var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
        var window = await PhoneTerminalTypingTests.Live(terminal, link);
        var pane = terminal.View.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
        var times = new List<double>();
        for (var i = 0; i < 100; i++)
        {
            var (before, rows) = (pane.Bounds.Height, 41 + (i % 2));
            var watch = Stopwatch.StartNew();
            window.KeyTextInput("a");
            link.Say(PhoneTerminalTypingTests.Screen(rows));
            while (pane.Bounds.Height == before)
            {
                Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "no echo on screen");
                Dispatcher.UIThread.RunJobs();
                await Task.Yield();
            }

            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        TestContext.Current.TestOutputHelper!.WriteLine(string.Create(CultureInfo.InvariantCulture, $"key to screen, fake: p50 {times[50]:0.00} ms, p95 {times[95]:0.00} ms"));
        window.Close();
    });
}
