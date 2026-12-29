using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Aw.Sindri.Ui.Views.Agents;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>A press on a warning row that has only just come under the pointer (issue 6113): the pointer's is ignored, the keyboard's is not.</summary>
public sealed partial class NewAgentFormFrameTests
{
    [Fact]
    public async Task A_click_on_a_row_that_just_appeared_is_ignored_and_a_later_one_opens_it_6113()
    {
        var open = await OnForm((form, view, window) =>
        {
            var clock = Arrived(form, view, window, "s2");
            Click(view, window, "s2");
            var atOnce = form.IsOpen;
            clock.Advance(TimeSpan.FromMilliseconds(500));
            Click(view, window, "s2");
            return Task.FromResult((atOnce, form.IsOpen));
        });

        Assert.Equal((true, false), open);
    }

    [Fact]
    public async Task A_click_on_a_row_that_just_moved_is_ignored_6113()
    {
        var open = await OnForm((form, view, window) =>
        {
            var clock = Arrived(form, view, window, "s1");
            clock.Advance(TimeSpan.FromSeconds(5));
            Take(form, "s1", "s2");   // a second row moves the older one up
            Settle(window);
            Click(view, window, "s1");
            return Task.FromResult(form.IsOpen);
        });

        Assert.True(open);
    }

    [Fact]
    public async Task The_keyboard_opens_a_row_that_just_appeared_6113()
    {
        var open = await OnForm((form, view, window) =>
        {
            _ = Arrived(form, view, window, "s2");
            RowButton(view, "s2").Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Settle(window);
            return Task.FromResult(form.IsOpen);
        });

        Assert.False(open);
    }

    [Fact]
    public async Task A_screen_readers_press_opens_a_row_that_just_appeared_6113()
    {
        var open = await OnForm((form, view, window) =>
        {
            _ = Arrived(form, view, window, "s2");
            ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(RowButton(view, "s2"))).Invoke();
            Settle(window);
            return Task.FromResult(form.IsOpen);
        });

        Assert.False(open);
    }

    [Fact]
    public async Task A_row_is_dimmed_in_place_until_it_takes_a_press_6113()
    {
        var seen = await OnForm((form, view, window) =>
        {
            var clock = Arrived(form, view, window, "s2");
            var row = RowButton(view, "s2");
            var fresh = (row.Opacity, row.Bounds);
            clock.Advance(TimeSpan.FromMilliseconds(500));
            Settle(window);
            return Task.FromResult((Fresh: fresh, Settled: (row.Opacity, row.Bounds)));
        });

        Assert.Equal((0.5, 1.0), (seen.Fresh.Opacity, seen.Settled.Opacity));
        Assert.Equal(seen.Fresh.Bounds, seen.Settled.Bounds);
    }

    [Fact]
    public async Task A_row_that_moved_is_dimmed_again_6113()
    {
        var opacity = await OnForm((form, view, window) =>
        {
            var clock = Arrived(form, view, window, "s1");
            clock.Advance(TimeSpan.FromSeconds(5));
            Settle(window);
            Take(form, "s1", "s2");   // a second row moves the older one up
            Settle(window);
            return Task.FromResult(RowButton(view, "s1").Opacity);
        });

        Assert.Equal(0.5, opacity);
    }

    private static FakeTimeProvider Arrived(ViewModels.Agents.NewAgentFormViewModel form, NewAgentFormView view, Window window, string id)
    {
        var clock = new FakeTimeProvider();
        view.Clock = clock;
        form.Ticket = "#12";
        Take(form, id);
        Settle(window);
        return clock;
    }

    private static void Click(NewAgentFormView view, Window window, string id)
    {
        var at = RowButton(view, id).TranslatePoint(new Point(10, 10), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
    }
}
