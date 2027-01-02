using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The Workshop page (continued): how its web page opens, goes and where it may go.</summary>
internal sealed partial class WorkshopPageViewModel
{
    private IWebPage OpenPage(IWebEngine from)
    {
        IWebPage? opened = null;
        opened = from.Open(address => opened is not null && ReferenceEquals(opened, Page) && MayOpen(address));
        opened.Changed += OnChanged;
        return opened;
    }

    // First out of the window (the view follows Page at once), then closed: an engine that is still in a window when it goes can crash the app.
    private void TakeOut()
    {
        StopWaiting();
        ResetBootstrapped();
        TakeOutSecond();
        (IsLoading, CanGoBack, CanGoForward) = (false, false, false);
        (Line, FailedTitle, FailedReason) = (string.Empty, string.Empty, string.Empty);
        if (Page is not { } page)
        {
            return;
        }

        Marking?.End(Labels.FaultPageClosed);
        Xray?.Close();
        page.Changed -= OnChanged;
        Page = null;
        _closing = Task.WhenAll(_closing, page.Close());
    }

    // The engine asks on a thread of its own: this only reads.
    private bool MayOpen(Uri address) => (LocalAddress.IsLocal(address) && !IsOwn(address)) || _emptyFrames.Contains(address.AbsoluteUri, StringComparer.Ordinal);

    private bool IsOwn(Uri address) => LocalAddress.IsLocal(address) && (address.Port == _remotePort || address.Port == sindri?.Invoke()?.Port);
}
