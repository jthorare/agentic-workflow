using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// The Workshop page (continued): the same app a second time beside the first (parity row 124). Each page is a web view of its own, which keeps its cookies and storage to itself, so the two
/// are signed in apart. The bar above moves both. A fault is marked with one page only.
/// </summary>
internal sealed partial class WorkshopPageViewModel
{
    private bool _wantsTwo;
    private bool _secondBootstrapped;

    /// <summary>The second page, which the view puts beside the first; null with one sign-in.</summary>
    public IWebPage? Second { get; private set => Set(ref field, value); }

    /// <summary>True while a second sign-in shows.</summary>
    public bool IsTwo => Second is not null;

    /// <summary>True when a second sign-in can be opened or closed: a page shows, and no fault is being marked.</summary>
    public bool CanSplit => IsPageShown && Marking is not { IsOpen: true };

    /// <summary>Opens the second sign-in, or closes it.</summary>
    internal void ToggleSecond()
    {
        if (!CanSplit || _engine is null || _address is not { } address)
        {
            return;
        }

        _wantsTwo = !IsTwo;
        if (_wantsTwo)
        {
            GoSecond(_engine, address);
        }
        else
        {
            TakeOutSecond();
        }

        ShowAll();
    }

    private void GoSecond(IWebEngine from, Uri address)
    {
        Second ??= OpenSecond(from);

        // A new web view has no session with the proxy yet, so its first visit goes through the bootstrap too.
        if (!_secondBootstrapped && _bootstrap is { } bootstrap && SameOrigin(address, bootstrap))
        {
            _secondBootstrapped = true;
            Second.Go(bootstrap);
        }
        else
        {
            Second.Go(address);
        }
    }

    private IWebPage OpenSecond(IWebEngine from)
    {
        IWebPage? opened = null;
        opened = from.Open(address => opened is not null && ReferenceEquals(opened, Second) && MayOpen(address));
        opened.Changed += OnSecondChanged;
        return opened;
    }

    private void TakeOutSecond()
    {
        _secondBootstrapped = false;
        if (Second is not { } page)
        {
            return;
        }

        page.Changed -= OnSecondChanged;
        Second = null;
        _closing = Task.WhenAll(_closing, page.Close());
    }

    // The second page only reports what stops it: the address bar and the buttons follow the first.
    private void OnSecondChanged(object? sender, WebPageEventArgs e)
    {
        switch (e.Step)
        {
            case WebPageStep.Refused:
                Say(Refusal(SanitizeAddress(e.Address)));
                break;
            case WebPageStep.BoxRefused:
                Say(Labels.WorkshopBox);
                break;
            case WebPageStep.Failed:
                Say(Labels.WorkshopSecondFailed(e.Reason));
                break;
            case WebPageStep.Crashed:
                _wantsTwo = false;
                TakeOutSecond();
                Say(Labels.WorkshopSecondStopped);
                ShowAll();
                break;
            default:
                break;
        }
    }
}
