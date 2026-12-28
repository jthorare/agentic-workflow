using System.Net;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Frames.SystemPage.Tests.Views;

/// <summary>What the System page suites of this project and of Aw.Sindri.Ui.Frames.Services.Tests (which links this file) both use.</summary>
internal static class SystemPageFrames
{
    internal static RouteAnswer CleanIndex(bool typical) => new(HttpStatusCode.OK, typical
        ? """{"sources":[{"source":"github","phase":"live","usable":true,"complete":true,"lastSync":null,"lastCode":null,"pull":"idle","records":60,"lastCommit":"2026-12-16T16:00:00Z"}],"concepts":{"enabled":true,"embedded":30,"pending":30}}"""
        : """{"sources":[],"concepts":{"enabled":true,"embedded":0,"pending":0}}""");

    // The default headless build has no pixels. The Skia proof run must produce a bitmap for every saved frame.
    internal static void CheckScreenshot(Window window, Action<ScreenshotPixels> check)
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("AW_UI_FRAMES"), "1", StringComparison.Ordinal))
        {
            return;
        }

        using var bitmap = window.CaptureRenderedFrame();
        Assert.NotNull(bitmap);
        var size = bitmap.PixelSize;
        var bytes = GC.AllocateArray<byte>(size.Width * size.Height * 4, pinned: true);
        bitmap.CopyPixels(new PixelRect(size), Marshal.UnsafeAddrOfPinnedArrayElement(bytes, 0), bytes.Length, size.Width * 4);
        check(new ScreenshotPixels(window, bytes, size.Width, bitmap.Format == PixelFormat.Rgba8888));
    }

    internal static string Words(Control root) =>
        string.Join(' ', root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
}
