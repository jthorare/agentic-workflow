using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Rendering.Tests.Views;

/// <summary>The terminal pane control paints the grid it is given (#3383): a cell's background lands in its own cell box, and the control reports how many columns and rows fit.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class TerminalPaneControlRenderingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<bool> OnUi(Action body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TerminalPaneControlRenderingTests).Assembly).Dispatch(() =>
        {
            body();
            return true;
        }, Token);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static (byte R, byte G, byte B) Pixel(Bitmap bitmap, int x, int y)
    {
        var buffer = Marshal.AllocHGlobal(4);
        try
        {
            bitmap.CopyPixels(new PixelRect(x, y, 1, 1), buffer, 4, 4);
            var bytes = new byte[4];
            Marshal.Copy(buffer, bytes, 0, 4);
            return bitmap.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? (bytes[0], bytes[1], bytes[2]) : (bytes[2], bytes[1], bytes[0]);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [Fact]
    public Task A_red_background_cell_paints_red_inside_its_box_and_not_in_the_blank_row_below() => OnUi(() =>
    {
        const string Esc = "\u001b";
        var grid = TerminalFrameParser.Parse($"{Esc}[41m  {Esc}[0m\n\n", "0 0 8 2 0 0 0 \n");
        var pane = new TerminalPaneControl { Width = 200, Height = 100, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var fits = new List<(int, int)>();
        pane.FitChanged += (_, e) => fits.Add((e.Columns, e.Rows));
        var window = new Window { Width = 200, Height = 100, Content = pane };
        window.Show();
        Settle(window);

        pane.Draw(grid);
        Settle(window);
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame: this project draws with Skia");

        var cell = pane.CellSize;
        Assert.True(cell.Width > 0 && cell.Height > 0);
        var (ir, ig, ib) = Pixel(frame, (int)(cell.Width * 0.5), (int)(cell.Height * 0.5));
        var (br, bg, bb) = Pixel(frame, (int)(cell.Width * 0.5), (int)(cell.Height * 1.5));
        Assert.Equal((0xCD, 0x31, 0x31), (ir, ig, ib));
        Assert.NotEqual((0xCD, 0x31, 0x31), (br, bg, bb));
        Assert.Contains(((int)(200 / cell.Width), (int)(100 / cell.Height)), fits);
    });

    [Fact]
    public Task Painting_the_same_frame_again_makes_no_new_brush_and_a_dim_cell_is_fainter_than_a_plain_one() => OnUi(() =>
    {
        const string Esc = "\u001b";
        var grid = TerminalFrameParser.Parse($"{Esc}[38;2;255;255;255m\u2588{Esc}[2m\u2588{Esc}[0m\n\n", "0 0 8 2 0 0 0 \n");
        var pane = new TerminalPaneControl { Width = 200, Height = 100, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var window = new Window { Width = 200, Height = 100, Content = pane };
        window.Show();
        Settle(window);

        pane.Draw(grid);
        Settle(window);
        window.CaptureRenderedFrame()?.Dispose();
        var made = pane.BrushesCreated;
        pane.Draw(grid);
        Settle(window);
        using var second = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame: this project draws with Skia");

        var cell = pane.CellSize;
        var (pr, _, _) = Pixel(second, (int)(cell.Width * 0.5), (int)(cell.Height * 0.5));
        var (dr, _, _) = Pixel(second, (int)(cell.Width * 1.5), (int)(cell.Height * 0.5));
        Assert.True(made > 0);
        Assert.Equal(made, pane.BrushesCreated);
        Assert.True(dr < pr, "the dim block is not fainter than the plain one");
    });

    // Shaping text is the costly part of a paint (#5742): a frame that changes one row shapes that row and takes the others as they were.
    [Fact]
    public Task A_frame_that_changes_one_row_shapes_only_that_row_and_paints_like_a_fresh_pane() => OnUi(() =>
    {
        const string Esc = "\u001b";
        const string Status = "0 0 8 4 0 0 0 \n";
        var kept = new TerminalPaneControl { Width = 200, Height = 100 };
        var fresh = new TerminalPaneControl { Width = 200, Height = 100 };
        var next = TerminalFrameParser.Parse($"{Esc}[31mred{Esc}[0m\nplain\n{Esc}[1;4mbold{Esc}[0m\nafter\n", Status);
        var window = new Window { Width = 200, Height = 200, Content = new StackPanel { Children = { kept, fresh } } };
        window.Show();
        Settle(window);

        kept.Draw(TerminalFrameParser.Parse($"{Esc}[31mred{Esc}[0m\nplain\n{Esc}[1;4mbold{Esc}[0m\nbefore\n", Status));
        Settle(window);
        window.CaptureRenderedFrame()?.Dispose();
        var first = kept.RunsShaped;
        kept.Draw(next);
        fresh.Draw(next);
        Settle(window);
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame: this project draws with Skia");

        Assert.Equal(4, first);
        Assert.Equal(5, kept.RunsShaped);
        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                Assert.Equal(Pixel(frame, x, y + 100), Pixel(frame, x, y));
            }
        }

        window.Close();
    });

    // A frame drawn while scrolled back holds history rows but the live cursor's position (#3829): its cursor cell must look like any blank cell.
    [Fact]
    public Task The_cursor_is_drawn_on_a_live_frame_and_not_on_a_frame_drawn_scrolled_back() => OnUi(() =>
    {
        var status = TerminalStatus.Parse("0 0 8 2 0 0 0");
        var pane = new TerminalPaneControl { Width = 200, Height = 100, HasPaneFocus = true, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var window = new Window { Width = 200, Height = 100, Content = pane };
        window.Show();
        Settle(window);

        pane.Draw(TerminalFrameParser.Parse(["", ""], status));
        Settle(window);
        (byte, byte, byte) live, liveBlank;
        using (var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame: this project draws with Skia"))
        {
            (live, liveBlank) = (Pixel(frame, (int)(pane.CellSize.Width * 0.5), (int)(pane.CellSize.Height * 0.5)), Pixel(frame, (int)(pane.CellSize.Width * 4.5), (int)(pane.CellSize.Height * 0.5)));
        }

        pane.Draw(TerminalFrameParser.Parse(["", ""], status with { Back = 5, Hist = 20 }));
        Settle(window);
        using var back = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame: this project draws with Skia");
        var scrolled = Pixel(back, (int)(pane.CellSize.Width * 0.5), (int)(pane.CellSize.Height * 0.5));

        Assert.NotEqual(liveBlank, live);
        Assert.Equal(liveBlank, scrolled);
    });

    // #5460: passing null to Draw clears rendered pixels back to the empty canvas background.
    [Fact]
    public Task Drawing_null_clears_previously_painted_cells() => OnUi(() =>
    {
        const string Esc = "\u001b";
        var grid = TerminalFrameParser.Parse($"{Esc}[41m  {Esc}[0m\n\n", "0 0 8 2 0 0 0 \n");
        var pane = new TerminalPaneControl { Width = 200, Height = 100, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var window = new Window { Width = 200, Height = 100, Content = pane };
        window.Show();
        Settle(window);

        pane.Draw(grid);
        Settle(window);
        (byte, byte, byte) painted;
        using (var first = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame: this project draws with Skia"))
        {
            painted = Pixel(first, (int)(pane.CellSize.Width * 0.5), (int)(pane.CellSize.Height * 0.5));
        }

        pane.Draw(grid: null);
        Settle(window);
        using var cleared = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame: this project draws with Skia");
        var after = Pixel(cleared, (int)(pane.CellSize.Width * 0.5), (int)(pane.CellSize.Height * 0.5));

        Assert.Equal((0xCD, 0x31, 0x31), painted);
        Assert.NotEqual((0xCD, 0x31, 0x31), after);
    });

    [Fact]
    public Task The_control_is_named_Terminal_for_assistive_technology() => OnUi(() =>
        Assert.Equal("Terminal", Avalonia.Automation.AutomationProperties.GetName(new TerminalPaneControl())));
}
