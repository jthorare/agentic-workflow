using System.Runtime.InteropServices;
using Avalonia.Threading;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// WebKitGTK's signals: how a page loads, where it wants to go and what it wants to ask. They come on GTK's thread, are answered there, and
/// go to the UI thread as posts. They never wait for it: the UI thread waits for GTK's at every pointer move and key, and the app would freeze.
/// </summary>
/// <param name="page">The WebKitWebView.</param>
/// <param name="mayOpen">Asked on GTK's thread before every navigation.</param>
/// <param name="tell">Told each step, on the UI thread.</param>
internal sealed class GtkPageSignals(nint page, Func<Uri, bool> mayOpen, Action<WebPageEventArgs> tell)
{
    private const int Navigation = 0;   // WebKitPolicyDecisionType
    private const int NewWindow = 1;
    private const int LeavingPage = 3;   // WebKitScriptDialogType: before unload

    // Not failures: the load was stopped by a newer one (WEBKIT_NETWORK_ERROR_CANCELLED), or refused by us
    // (WEBKIT_POLICY_ERROR_FRAME_LOAD_INTERRUPTED_BY_POLICY_CHANGE).
    private const int Cancelled = 302;
    private const int Refused = 102;

    // GTK keeps the addresses of these, so they are never collected.
    private static readonly WebKitGtk.LoadChanged _changed = static (_, step, data) => Of(data)?.Changed(step);
    private static readonly WebKitGtk.LoadFailed _failed = static (_, _, address, error, data) =>
    {
        Of(data)?.Failed(address, error);
        return 1;   // the Workshop says it: WebKit's own error page stays away
    };

    private static readonly WebKitGtk.PolicyAsked _policy = static (_, decision, type, data) => Of(data) is { } signals && signals.Refuses(decision, type) ? 1 : 0;
    private static readonly WebKitGtk.BoxAsked _box = static (_, box, data) =>
    {
        Of(data)?.RefuseBox(box);
        return 1;   // answered: WebKit's own box, which can't be read or closed offscreen, stays away
    };

    private static readonly WebKitGtk.Destroyed _destroyed = static (data, _) => GCHandle.FromIntPtr(data).Free();

    private WebPageEventArgs? _refused;

    /// <summary>Follows the page until it is destroyed.</summary>
    internal void Connect() => _ = GtkThread.Run(() =>
    {
        _ = WebKitGtk.Connect(page, "load-changed", _changed, Hold(), _destroyed, 0);
        _ = WebKitGtk.Connect(page, "load-failed", _failed, Hold(), _destroyed, 0);
        _ = WebKitGtk.Connect(page, "decide-policy", _policy, Hold(), _destroyed, 0);
        _ = WebKitGtk.Connect(page, "script-dialog", _box, Hold(), _destroyed, 0);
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

    // True when the page may not go there; WebKit then does nothing more.
    private bool Refuses(nint decision, int type)
    {
        if (type is not (Navigation or NewWindow))
        {
            return false;
        }

        var text = Wanted(decision);
        var address = Address(text);
        var opens = address is not null && mayOpen(address);
        if (!opens)
        {
            Refuse(new WebPageEventArgs(WebPageStep.Refused, address));
        }
        else if (type == Navigation)
        {
            return false;
        }
        else if (!string.Equals(address?.Scheme, "about", StringComparison.Ordinal))
        {
            WebKitGtk.Load(page, text);   // there is one page: a link to a new window opens in it
        }

        WebKitGtk.Ignore(decision);
        return true;
    }

    private static nint Wanted(nint decision) =>
        WebKitGtk.Action(decision) is not 0 and var action && WebKitGtk.Request(action) is not 0 and var request ? WebKitGtk.RequestAddress(request) : 0;

    // Unanswered, a box means Cancel. A page that asks "leave this page?" is left: the person already chose to go.
    private void RefuseBox(nint box)
    {
        if (WebKitGtk.BoxType(box) == LeavingPage)
        {
            WebKitGtk.Confirm(box, 1);
            return;
        }

        Refuse(new WebPageEventArgs(WebPageStep.BoxRefused, address: null));
    }

    // A page can ask thousands of times a second: one post at a time, behind the person's own input, tells the newest.
    private void Refuse(WebPageEventArgs step)
    {
        if (Interlocked.Exchange(ref _refused, step) is null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (Interlocked.Exchange(ref _refused, value: null) is { } newest)
                {
                    tell(newest);
                }
            }, DispatcherPriority.Background);
        }
    }

    private static Uri? Address(nint text) => Uri.TryCreate(Marshal.PtrToStringUTF8(text), UriKind.Absolute, out var address) ? address : null;

    private void Post(WebPageEventArgs step) => Dispatcher.UIThread.Post(() => tell(step));
}
