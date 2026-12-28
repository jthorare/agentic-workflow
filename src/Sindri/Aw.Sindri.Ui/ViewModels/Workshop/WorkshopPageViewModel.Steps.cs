using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The Workshop page (continued): what the engine reports, and what the page then says.</summary>
internal sealed partial class WorkshopPageViewModel
{
    // Everything a step can change besides the page, the address and the line, which say it themselves.
    private static readonly string[] _states =
    [
        nameof(Missing), nameof(IsMissing), nameof(IsEmpty), nameof(IsPageShown), nameof(IsFailed), nameof(FailedTitle), nameof(FailedReason), nameof(IsLoading),
        nameof(HasLine), nameof(CanOpen), nameof(CanReload), nameof(CanGoBack), nameof(CanGoForward), nameof(IsOpenMain),
    ];

    private bool _isRefusal;

    private void OnChanged(object? sender, WebPageEventArgs e)
    {
        switch (e.Step)
        {
            case WebPageStep.Started:
                (FailedTitle, FailedReason) = (string.Empty, string.Empty);
                Loading(e.Address ?? _address);
                break;
            case WebPageStep.Arrived:
                Arrived(e);
                break;
            case WebPageStep.Failed:
                Fail(Labels.WorkshopFailedTitle(Words(e.Address ?? _address)), Labels.WorkshopFailedText(e.Reason));
                break;
            case WebPageStep.Crashed:
                TakeOut();   // the page is of no use any more: Try again opens a new one
                Fail(Labels.WorkshopCrashedTitle, Labels.WorkshopCrashedText);
                break;
            case WebPageStep.Finished:
            default:
                StopLoading();
                break;
        }

        ShowAll();
    }

    private static string Words(Uri? address) => address is null ? string.Empty : LocalAddress.Words(address);

    private void Arrived(WebPageEventArgs e)
    {
        StopLoading();
        (CanGoBack, CanGoForward) = (e.CanGoBack, e.CanGoForward);
        if (e.Address is not { } address || !LocalAddress.IsLocal(address))
        {
            return;
        }

        _address = address;
        var words = LocalAddress.Words(address);
        if (string.Equals(AddressText, _shownWords, StringComparison.Ordinal))
        {
            AddressText = words;
        }

        _shownWords = words;
    }

    private void Fail(string title, string reason)
    {
        StopLoading();
        (Line, FailedTitle, FailedReason) = (string.Empty, title, reason);
    }

    private void Loading(Uri? address)
    {
        StopWaiting();
        (IsLoading, _isRefusal) = (true, false);
        var words = Words(address);
        Line = Labels.WorkshopOpening(words);
        _silence = clock.CreateTimer(_ => _ui.PostOrInline(() => Silent(words)), state: null, _silentAfter, Timeout.InfiniteTimeSpan);
    }

    private void Silent(string words)
    {
        if (IsLoading)
        {
            Line = Labels.WorkshopSlow(words);
        }
    }

    // What was refused stays to be read; only the words of the load itself go with it.
    private void StopLoading()
    {
        StopWaiting();
        if (IsLoading)
        {
            IsLoading = false;
            if (!_isRefusal)
            {
                Line = string.Empty;
            }
        }
    }

    private void StopWaiting()
    {
        _silence?.Dispose();
        _silence = null;
    }

    // A refusal: of what was typed, or of where the page wanted to go.
    private void Say(string line)
    {
        (Line, _isRefusal) = (line, true);
        OnChanged(nameof(HasLine));
    }

    private void ShowAll()
    {
        foreach (var name in _states)
        {
            OnChanged(name);
        }
    }
}
