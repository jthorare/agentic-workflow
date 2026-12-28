using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What the app gives the head for the app switcher's cover: its colour, and word that a frame has been drawn.</summary>
[Trait("Lane", "unit")]
public sealed class CoverFrameTests
{
    [Theory]
    [InlineData(false, "#08090a")]
    [InlineData(true, "#f7f8f9")]
    public Task The_cover_has_the_canvas_colour_of_the_look_the_phone_is_in(bool light, string canvas) => OnUi(() =>
    {
        var app = (PhoneApp)Application.Current!; // why: the headless session starts the app
        app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        try
        {
            Assert.Equal(Color.Parse(canvas), app.Canvas);
        }
        finally
        {
            app.RequestedThemeVariant = ThemeVariant.Default;
        }
    });

    [Fact]
    public Task A_frame_of_a_view_on_a_window_ends_when_it_is_drawn() => OnUi(static () =>
    {
        var view = new Border();
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = PhoneApp.Drawn(view);
        Assert.False(frame.IsCompleted);
        for (var tick = 0; !frame.IsCompleted; tick++)
        {
            Assert.True(tick < 10, "the frame was not drawn in 10 ticks of the render timer");
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(frame.IsCompletedSuccessfully);
        window.Close();
    });

    [Fact]
    public Task A_view_that_is_on_no_window_has_no_frame() => OnUi(static () =>
    {
        var frame = PhoneApp.Drawn(new Border());
        Assert.True(frame.IsFaulted);
        _ = frame.Exception;
    });

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CoverFrameTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
