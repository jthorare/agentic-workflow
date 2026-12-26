using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>A pane that was sized before it came on screen measures its cell again there, where the app's mono font is found.</summary>
[Lane(TestLane.Integration)]
public sealed class TerminalPaneAttachTests
{
    [Fact]
    public Task A_cell_measured_before_the_pane_was_on_screen_is_measured_again_with_the_mono_font() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TerminalPaneAttachTests).Assembly).Dispatch(
        () =>
        {
            var pane = new TerminalPaneControl { TerminalFontSize = 11 };   // the size is set first, as the phone's terminal does
            var early = pane.CellSize;
            var window = new Window { Content = pane, Width = 400, Height = 300 };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var mono = Assert.IsType<FontFamily>(pane.FindResource("Font.Mono"));
            var cell = new FormattedText("M", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(mono), 11, Brushes.White);
            Assert.NotEqual(cell.Width, early.Width);   // else this test says nothing
            Assert.Equal(new Size(cell.Width, Math.Ceiling(cell.Height)), pane.CellSize);
            window.Close();
            return Task.CompletedTask;
        },
        TestContext.Current.CancellationToken);
}
