using System.Runtime.InteropServices;
using Avalonia.Threading;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// WebKitGTK's own word on how a page loads: load-changed and load-failed. They come on GTK's thread and go to the UI thread as posts,
/// never as a wait, so neither thread can hold the other.
/// </summary>
/// <param name="page">The WebKitWebView.</param>
/// <param name="tell">Told each step, on the UI thread.</param>
internal sealed class GtkPageSignals(nint page, Action<WebPageEventArgs> tell)
{
    // Not failures: the load was stopped by a newer one (WEBKIT_NETWORK_ERROR_CANCELLED), or refused by us
    // (WEBKIT_POLICY_ERROR_FRAME_LOAD_INTERRUPTED_BY_POLICY_CHANGE).
    private const int Cancelled = 302;
    private const int Refused = 102;

    // GTK keeps the addresses of these three, so they are never collected.
    private static readonly WebKitGtk.LoadChanged _changed = static (_, step, data) => Of(data)?.Changed(step);
    private static readonly WebKitGtk.LoadFailed _failed = static (_, _, address, error, data) =>
    {
        Of(data)?.Failed(address, error);
        return 1;   // the Workshop says it: WebKit's own error page stays away
    };

    private static readonly WebKitGtk.Destroyed _destroyed = static (data, _) => GCHandle.FromIntPtr(data).Free();

    /// <summary>Follows the page until it is destroyed.</summary>
    internal void Connect() => _ = GtkThread.Run(() =>
    {
        _ = WebKitGtk.Connect(page, "load-changed", _changed, Hold(), _destroyed, 0);
        _ = WebKitGtk.Connect(page, "load-failed", _failed, Hold(), _destroyed, 0);
    });

    /// <summary>Goes one page back.</summary>
    internal void Back() => _ = GtkThread.Run(() => WebKitGtk.GoBack(page));

    /// <summary>Goes one page forward.</summary>
    internal void Forward() => _ = GtkThread.Run(() => WebKitGtk.GoForward(page));

    private static GtkPageSignals? Of(nint data) => GCHandle.FromIntPtr(data).Target as GtkPageSignals;

    private nint Hold() => GCHandle.ToIntPtr(GCHandle.Alloc(this));

    // WebKitLoadEvent: 0 started, 1 redirected, 2 committed, 3 finished
    private void Changed(int step)
    {
        WebPageStep? said = step switch
        {
            0 => WebPageStep.Started,
            2 => WebPageStep.Arrived,
            3 => WebPageStep.Finished,
            _ => null,
        };
        if (said is { } known)
        {
            Post(new WebPageEventArgs(known, Address(WebKitGtk.Address(page)))
            {
                CanGoBack = WebKitGtk.CanGoBack(page) != 0,
                CanGoForward = WebKitGtk.CanGoForward(page) != 0,
            });
        }
    }

    // GError: a domain and a code of 4 bytes each, then the message.
    private void Failed(nint address, nint error)
    {
        var code = Marshal.ReadInt32(error, 4);
        if (code is not (Cancelled or Refused))
        {
            Post(new WebPageEventArgs(WebPageStep.Failed, Address(address)) { Reason = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(error, 8)) });
        }
    }

    private static Uri? Address(nint text) => Uri.TryCreate(Marshal.PtrToStringUTF8(text), UriKind.Absolute, out var address) ? address : null;

    private void Post(WebPageEventArgs step) => Dispatcher.UIThread.Post(() => tell(step));
}
