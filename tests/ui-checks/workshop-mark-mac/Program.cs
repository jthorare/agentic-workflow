using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Aw.Sindri.Ui.Views;
using Aw.Sindri.Ui.Views.Workshop;

AppBuilder.Configure<SindriApp>().UsePlatformDetect().WithInterFont().SetupWithoutStarting();
using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(30));
Environment.ExitCode = 2;
Dispatcher.UIThread.Post(async () =>
{
    try
    {
        await CheckMark(args.Single(), timer.Token);
        Environment.ExitCode = 0;
    }
    catch (Exception error)
    {
        Console.Error.WriteLine(error);
        Environment.ExitCode = 1;
    }
    finally
    {
        timer.Cancel();
    }
});
Dispatcher.UIThread.MainLoop(timer.Token);

static async Task CheckMark(string tag, CancellationToken token)
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var url = new Uri($"http://{listener.LocalEndpoint}/");
    var served = Serve(listener, tag, token);
    var page = new SystemWebPage(uri => uri == url);
    var marking = new FaultMarkViewModel(new FakeSindriApi(), () => url, () => page, TimeProvider.System);
    // WorkshopPage shows the form column only while Marking.IsOpen.
    var form = new FaultForm { DataContext = marking, Margin = new Thickness(12), IsVisible = marking.IsOpen };
    marking.PropertyChanged += (_, e) =>
    {
        if (e.PropertyName == nameof(marking.IsOpen)) form.IsVisible = marking.IsOpen;
    };
    Grid.SetColumn(form, 1);
    var layer = new MarkLayer { DataContext = marking };
    var surface = new WebSurface { Page = page };
    var panel = new Panel { Height = 400, VerticalAlignment = VerticalAlignment.Top, Children = { surface, layer } };
    var window = new Window
    {
        Title = "Workshop marking test",
        Width = 760,
        Height = 600,
        WindowStartupLocation = WindowStartupLocation.CenterScreen,
        Content = new Grid { ColumnDefinitions = new("400,*"), Children = { panel, form } },
    };
    page.Go(url);
    window.Show();
    try
    {
        await served;
        async Task<string?> Clicks() => (await page.Run("String(window.count)", token))?.Trim('"');
        for (var i = 0; i < 60 && await Clicks() != "0"; i++) await Task.Delay(100, token);
        Require(await Clicks() == "0", "The local test page did not load.");
        var owner = Handle(window);
        var outline = layer.GetControl<Border>("MarkOutline");
        async Task<nint> StartAndHover()
        {
            Require(!form.IsEffectivelyVisible, "The form was already open.");
            await marking.Start(token);
            await Until(() => Input.Target(owner) != 0 && Input.Target(owner) != owner, "No window above WKWebView", token);
            var overlay = Input.Target(owner);
            Require(Input.Hover(owner, overlay) == 1, "No active mouse tracking area over the page.");
            await Until(() => outline.IsEffectivelyVisible && outline.Bounds.Width > 0, "No hover outline", token);
            CheckOutline(outline, overlay);
            await Until(() => Input.AbovePage(owner, overlay) == 1, "The red edges are obscured above WKWebView", token);
            return overlay;
        }

        async Task CheckRestored(string action, string before, string after)
        {
            await Until(() => !marking.IsMarking && !form.IsEffectivelyVisible && !outline.IsEffectivelyVisible &&
                marking.Outline is null && !window.OwnedWindows.Any() && Input.Target(owner) == owner,
                $"{action} did not remove the overlay and restore WKWebView", token);
            Require(await Clicks() == before, $"{action} triggered a page action.");
            Input.Click(owner, owner);
            for (var i = 0; i < 40 && await Clicks() == before; i++) await Task.Delay(100, token);
            Require(await Clicks() == after, $"The normal click after {action} did not run the page action exactly once.");
        }

        await Until(() => Input.Target(owner) == owner, "WKWebView is not visible", token);
        var pageVisible = await CheckComposition(owner, 0, token);
        var target = await StartAndHover();
        var marked = await CheckComposition(owner, target, token);
        Console.WriteLine(pageVisible && marked
            ? "PASS ScreenCaptureKit: all four red edges over the blue page control and light background"
            : "SKIP ScreenCaptureKit: test-window capture unavailable. Verified native window order at all four edges.");
        Require(Input.Target(owner) == target, "The outline moved behind the page.");
        Input.Click(owner, target);
        await Until(() => marking.Picture is { IsBlank: false }, "No nonblank WKWebView picture", token);
        Require(marking.Part?.Tag == tag && form.IsEffectivelyVisible, $"Wrong selection or missing form: {marking.PartText}");
        Require(await Clicks() == "0", "The marking click also ran the page action.");
        Input.Escape(owner);
        await CheckRestored("Esc", "0", "1");
        Console.WriteLine($"PASS {tag}: native overlay, red hover outline, selected part, nonblank picture, form, 0 page clicks, Esc, 1 page click");

        await StartAndHover();
        var stop = form.GetControl<Button>("FaultStopButton");
        Require(!marking.HasPart && stop.IsEffectivelyVisible && stop.IsEffectivelyEnabled, "Cannot stop while hovering.");
        stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CheckRestored("Stop marking", "1", "2");
        Console.WriteLine($"PASS {tag}: Stop marking during hover removed the outline and window, next click reached the page once");
    }
    finally
    {
        window.Close();
        await page.Close();
    }
}

// WKWebView can execute script before its first frame reaches the window server.
// Wait for real page pixels first, then for the same page under all four red edges.
static async Task<bool> CheckComposition(nint owner, nint overlay, CancellationToken token)
{
    for (var attempt = 0; attempt < 12; attempt++)
    {
        Input.Capture(owner, overlay);
        await Until(() => Input.CaptureResult() != 0, "Timed out capturing test windows", token);
        if (Input.CaptureResult() == 1) return true;
        if (Input.CaptureResult() == -1 && attempt == 0) return false;
        await Task.Delay(100, token);
    }

    throw new InvalidOperationException(overlay == 0
        ? "WKWebView did not paint the blue control on a light background."
        : "The composed page lacks a red edge, blue control or clear background.");
}

static async Task Serve(TcpListener listener, string tag, CancellationToken token)
{
    var control = tag == "a" ? """<a href="#" onclick="window.count++;return false">Local link</a>"""
        : """<button onclick="window.count++">Local button</button>""";
    var body = $$"""
        <!doctype html><style>body{background:#e5ebf4}
        button,a{position:fixed;left:20%;top:20%;width:60%;height:60%;font:24px sans-serif;color:white;background:#23528b;border:none}</style>
        {{control}}<script>window.count=0</script>
        """;
    using var client = await listener.AcceptTcpClientAsync(token);
    using var stream = client.GetStream();
    _ = await stream.ReadAsync(new byte[4096], token);
    await stream.WriteAsync(Encoding.ASCII.GetBytes(
        $"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"), token);
}

// Render only the app's topmost overlay. Check the midpoint of its two-pixel left border.
static void CheckOutline(Border outline, nint target)
{
    var host = TopLevel.GetTopLevel(outline) ?? throw new InvalidOperationException("Detached outline.");
    Require(Handle(host) == target, "The outline is behind the native hit target.");
    Require(outline.Bounds == new Rect(80, 80, 240, 240), $"Wrong hover bounds: {outline.Bounds}");
    using var bitmap = new RenderTargetBitmap(new PixelSize(400, 400), new Vector(96, 96));
    bitmap.Render(host);
    var pixel = GC.AllocateArray<byte>(4, pinned: true);
    bitmap.CopyPixels(new PixelRect(81, 200, 1, 1), Marshal.UnsafeAddrOfPinnedArrayElement(pixel, 0), 4, 4);
    var red = bitmap.Format == PixelFormat.Rgba8888 ? 0 : 2;
    Require(pixel[3] > 200 && pixel[red] > pixel[1] + 60 && pixel[red] > pixel[2 - red] + 60,
        $"Expected a red border pixel, got {Convert.ToHexString(pixel)}.");
}

static nint Handle(TopLevel window) =>
    Input.Owner(window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("No native window."));

static async Task Until(Func<bool> ready, string failure, CancellationToken token)
{
    for (var i = 0; i < 50 && !ready(); i++) await Task.Delay(100, token);
    Require(ready(), failure);
}

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

internal static class Input
{
    [DllImport("libInput.dylib")] internal static extern nint Owner(nint handle);
    [DllImport("libInput.dylib")] internal static extern nint Target(nint owner);
    [DllImport("libInput.dylib")] internal static extern int AbovePage(nint owner, nint overlay);
    [DllImport("libInput.dylib")] internal static extern void Capture(nint owner, nint overlay);
    [DllImport("libInput.dylib")] internal static extern int CaptureResult();
    [DllImport("libInput.dylib")] internal static extern int Hover(nint owner, nint window);
    [DllImport("libInput.dylib")] internal static extern void Click(nint owner, nint window);
    [DllImport("libInput.dylib")] internal static extern void Escape(nint owner);
}
