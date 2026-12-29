using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The phone's Increase Contrast and Reduce Motion, also when they change while the app is open.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneSettingsFollowTests
{
    private static readonly string[] _words = ["Ink", "InkMuted", "InkSubtle", "Link", "PrimaryHover", "Error", "ErrorChipText", "Attention", "Success"];

    private static readonly string[] _behind = ["Canvas", "Surface1", "Surface2", "AttentionSoft", "ErrorSoft", "SuccessSoft", "PrimarySoft"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task With_more_contrast_every_text_colour_holds_seven_to_one(bool dark) => OnUi((_, system) =>
    {
        var look = dark ? ThemeVariant.Dark : ThemeVariant.Light;

        system.ChangeLook(contrast: true, stiller: false);

        foreach (var words in _words)
        {
            foreach (var behind in _behind)
            {
                var ratio = Ratio(Of(words, look), Of(behind, look));
                Assert.True(ratio >= 7, FormattableString.Invariant($"{words} on {behind}: {ratio:0.00}"));
            }
        }

        Assert.True(Ratio(Of("OnPrimary", look), Of("Primary", look)) >= 7);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_change_while_the_app_is_open_repaints_and_off_brings_the_colours_back(bool dark) => OnUi((app, system) =>
    {
        var look = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var words = new TextBlock();
        words[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("Brush.InkSubtle");
        var window = new Window { RequestedThemeVariant = look, Content = words };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var plain = Painted(words);

        system.ChangeLook(contrast: true, stiller: false);
        Dispatcher.UIThread.RunJobs();
        var strong = Painted(words);
        system.ChangeLook(contrast: false, stiller: false);
        Dispatcher.UIThread.RunJobs();

        Assert.NotEqual(plain, strong);
        Assert.Equal(Of("InkSubtle", look), Painted(words));
        Assert.Equal(plain, Painted(words));
        window.Close();
    });

    [Fact]
    public Task With_less_motion_the_view_stops_its_switches_sliding() => OnUi((_, system) =>
    {
        var view = new PhoneView();
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain("reduce-motion", view.Classes);

        system.ChangeLook(contrast: false, stiller: true);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("reduce-motion", view.Classes);

        system.ChangeLook(contrast: false, stiller: false);
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain("reduce-motion", view.Classes);
        window.Close();
    });

    private static Color Painted(TextBlock words) => Assert.IsAssignableFrom<ISolidColorBrush>(words.Foreground).Color;

    private static Color Of(string name, ThemeVariant look)
    {
        Assert.True(Application.Current!.TryGetResource("Color." + name, look, out var found));
        return Assert.IsType<Color>(found);
    }

    private static double Ratio(Color one, Color other)
    {
        var (a, b) = (Light(one), Light(other));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Light(Color color) => (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));

    private static double Linear(byte channel) => channel <= 10 ? channel / 255d / 12.92 : Math.Pow(((channel / 255d) + 0.055) / 1.055, 2.4);

    // why: the app is one for all tests, so the settings are off again when a test ends
    private static Task OnUi(Action<PhoneApp, FakePhoneSystem> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneSettingsFollowTests).Assembly).Dispatch(
        () =>
        {
            var app = (PhoneApp)Application.Current!;
            var system = new FakePhoneSystem();
            var stop = app.Follow(system);
            try
            {
                body(app, system);
            }
            finally
            {
                system.ChangeLook(contrast: false, stiller: false);
                stop.Dispose();
            }
        },
        TestContext.Current.CancellationToken);
}
