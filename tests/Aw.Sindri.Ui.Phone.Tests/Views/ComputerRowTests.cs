using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The computer's row (issue 6138): two computers must never look the same, so the Mate's buttons make way for the whole name.</summary>
[Trait("Lane", "integration")]
public sealed class ComputerRowTests
{
    public static MatrixTheoryData<string, double, bool> Sizes => new(["9-mate", "9c-mate-terminal"], [1, 1.5, 4], [false, true]);

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task The_computers_whole_name_shows_beside_or_above_the_buttons(string fixture, double text, bool open) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ComputerRowTests).Assembly).Dispatch(
        () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, text);
            try
            {
                var (width, height) = open ? (866.0, 669.0) : (381.0, 678.0);
                var view = new PhoneView();
                view.Slot.Content = PhoneFixtures.Make(fixture);
                var window = new Window { Width = width, Height = height, Content = view };
                window.Show();
                Dispatcher.UIThread.RunJobs();

                var name = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, "studio-mac", StringComparison.Ordinal));
                Assert.DoesNotContain(name.TextLayout.TextLines, static l => l.HasCollapsed);
                var pill = name.FindAncestorOfType<Button>()!;
                var buttons = window.GetVisualDescendants().OfType<MateRowView>().SelectMany(static r => r.GetVisualDescendants().OfType<Button>()).Where(static b => b.IsEffectivelyVisible).ToList();

                // why: on the closed phone a terminal covers the chat, and the model's button waits behind it
                Assert.Equal(!open && string.Equals(fixture, "9c-mate-terminal", StringComparison.Ordinal) ? 1 : 2, buttons.Count);
                Assert.All(buttons, b => Assert.InRange(b.TranslatePoint(new Point(b.Bounds.Width, 0), window)!.Value.X, 0, width));
                // with "Type" and "Fit to phone" on the title's row the computer is beside the buttons, else it is on that row, over them
                if (text <= 1)
                {
                    var beside = string.Equals(fixture, "9c-mate-terminal", StringComparison.Ordinal) ? 0 : pill.Bounds.Height;
                    Assert.All(buttons, b => Assert.InRange(b.TranslatePoint(default, window)!.Value.Y - pill.TranslatePoint(default, window)!.Value.Y, beside - 4, beside + 4));
                }
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);
}
