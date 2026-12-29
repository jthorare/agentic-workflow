using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>
/// Draws every screen with made-up data for a person to look at, closed and open, light and dark. scripts/phone-pictures.sh
/// runs it and gives the folder, the text size and the name part in AW_PHONE_PICTURES*; in every other run it is skipped.
/// </summary>
[Trait("Lane", "integration")]
public sealed class PhonePicturesTests
{
    // The sizes of ScreenTests: the Duo's screens in points, without the column on the right.
    private static readonly (string Name, Size Size)[] _poses = [("closed", new(381, 678)), ("open", new(866, 669))];

    private static readonly (string Name, ThemeVariant Theme)[] _looks = [("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark)];

    [Fact]
    public async Task Every_screen_is_drawn_into_the_named_folder()
    {
        var folder = Environment.GetEnvironmentVariable("AW_PHONE_PICTURES");
        Assert.SkipUnless(folder is { Length: > 0 }, "scripts/phone-pictures.sh runs this");
        Assert.SkipUnless(string.Equals(Environment.GetEnvironmentVariable("AW_UI_FRAMES"), "1", StringComparison.Ordinal), "pixels are drawn only with AW_UI_FRAMES=1");
        var only = Environment.GetEnvironmentVariable("AW_PHONE_PICTURES_ONLY") ?? string.Empty;
        var text = Environment.GetEnvironmentVariable("AW_PHONE_PICTURES_TEXT") is { Length: > 0 } size ? double.Parse(size, CultureInfo.InvariantCulture) : 1;
        var names = PhoneFixtures.Names.Where(n => n.Contains(only, StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.True(names.Count > 0, $"no screen's name holds '{only}'");
        // why: a name is put into a file name and into the script's page as it is
        var odd = names.Where(static n => !n.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')).ToList();
        Assert.True(odd.Count == 0, $"a screen's name holds other than letters, digits, '.' and '-': {string.Join(", ", odd)}");

        _ = Directory.CreateDirectory(folder);
        var failed = new List<string>();
        foreach (var name in names)
        {
            await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhonePicturesTests).Assembly).Dispatch(() => Draw(name, folder, text, failed), TestContext.Current.CancellationToken);
        }

        if (failed.Count > 0)
        {
            Assert.Fail($"{failed.Count} pictures were not drawn:\n{string.Join('\n', failed)}");
        }
    }

    private static void Draw(string name, string folder, double text, List<string> failed)
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            foreach (var (pose, size) in _poses)
            {
                foreach (var (look, theme) in _looks)
                {
                    // why: one screen that throws must not stop the others, and it has to be named
                    try
                    {
                        Save(name, size, theme, Path.Combine(folder, $"{name}__{pose}-{look}.png"));
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        failed.Add($"{name} {pose}-{look}: {e.Message}");
                    }
                }
            }
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    }

    private static void Save(string name, Size size, ThemeVariant theme, string file)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(name);
        var window = new Window { Width = size.Width, Height = size.Height, Content = view, RequestedThemeVariant = theme };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Settle();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame.Save(file, new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
        }
    }

    // why: as in ScreenTests, a picture taken at once has a chevron mid-turn
    private static void Settle()
    {
        var from = TimeProvider.System.GetTimestamp();
        while (TimeProvider.System.GetElapsedTime(from) < TimeSpan.FromMilliseconds(250))
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
