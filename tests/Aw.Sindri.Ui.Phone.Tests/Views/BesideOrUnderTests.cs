using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Layout;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A sentence beside buttons that wrapped.</summary>
[Trait("Lane", "integration")]
public sealed class BesideOrUnderTests
{
    [Fact]
    public Task The_sentence_is_measured_in_the_room_it_gets_beside_wrapped_buttons() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BesideOrUnderTests).Assembly).Dispatch(
        () =>
        {
            var words = new TextBlock { Text = "a an it is to be or so we go on at it as if to do so", FontSize = 13, TextWrapping = TextWrapping.Wrap };
            var buttons = new WrapPanel { Children = { new Border { Width = 200, Height = 44 }, new Border { Width = 200, Height = 44 } } };
            var window = new Window { Width = 381, Height = 678, Content = new StackPanel { Children = { new BesideOrUnder { Spacing = 8, WrappedEnd = 24, Children = { words, buttons } } } } };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(200, buttons.Bounds.Width);
            Assert.True(words.DesiredSize.Width <= words.Bounds.Width + 0.5, string.Create(CultureInfo.InvariantCulture, $"the sentence needs {words.DesiredSize.Width} and has {words.Bounds.Width}"));
            window.Close();
        },
        TestContext.Current.CancellationToken);
}
