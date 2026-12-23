using Avalonia;
using Avalonia.Headless;
using Aw.Sindri.Ui.Phone.Tests.Views;
using Aw.Sindri.Ui.Phone.Views;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The phone app's theme under Avalonia's headless platform. It draws with Skia, and saves PNGs, only with AW_UI_FRAMES=1.</summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
    {
        var draw = string.Equals(Environment.GetEnvironmentVariable("AW_UI_FRAMES"), "1", StringComparison.Ordinal);
        var builder = AppBuilder.Configure<PhoneApp>();
        return (draw ? builder.UseSkia() : builder)
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = !draw });
    }
}
