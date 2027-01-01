using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// The Workshop page (issue 7046): the page of an app that runs on this computer, inside Sindri. The web page lives only while the
/// Workshop shows. Leaving it, hiding the window and quitting take it out first and then close it, which ends the engine's processes.
/// </summary>
/// <param name="engine">The system's web engine, or null for a head with none.</param>
/// <param name="clock">Tells when an app has been silent for too long.</param>
/// <param name="sindri">The address of the running Sindri, which is no app to show here. Read on any thread.</param>
internal sealed partial class WorkshopPageViewModel(IWebEngine? engine, TimeProvider clock, Func<Uri?>? sindri = null) : ObservableObject
{
    private static readonly TimeSpan _silentAfter = TimeSpan.FromSeconds(10);

    // A frame a page makes for itself starts at one of these; neither loads anything.
    private static readonly string[] _emptyFrames = ["about:blank", "about:srcdoc"];

    private readonly IWebEngine? _engine = engine;
    private readonly UiContext _ui = new();
    private ITimer? _silence;
    private Task _closing = Task.CompletedTask;
    private Uri? _address;
    private string _shownWords = string.Empty;
    private volatile int _remotePort;
    private int _asked;
    private bool _isShown;
    private bool _isEnding;

    /// <summary>Raised when the Workshop shows again.</summary>
    internal event EventHandler? Shown;

    /// <summary>Reads which ports are Sindri's own before an address opens; false while nobody can know. Null when no Sindri belongs to this page.</summary>
    internal Func<Task<bool>>? ReadOwnPorts { get; set; }

    /// <summary>Marks a fault on the page (issue 7048), or null when nobody can keep one.</summary>
    public FaultMarkViewModel? Marking
    {
        get;
        init
        {
            field = value;
            value?.PropertyChanged += (_, e) =>
            {
                if (string.Equals(e.PropertyName, nameof(FaultMarkViewModel.CanMark), StringComparison.Ordinal))
                {
                    OnChanged(nameof(CanMark));
                }

                if (string.Equals(e.PropertyName, nameof(FaultMarkViewModel.IsOpen), StringComparison.Ordinal))
                {
                    OnChanged(nameof(CanSplit));
                }
            };
        }
    }

    /// <summary>True when a part of the shown page can be marked: not while it is on its way, because then nobody sees what a click would hit.</summary>
    public bool CanMark => IsPageShown && !IsLoading && !IsTwo && Marking is { CanMark: true };

    /// <summary>The address as typed; it follows the page, unless a person is changing it.</summary>
    public string AddressText { get; set => Set(ref field, value ?? string.Empty); } = string.Empty;

    /// <summary>The open web page, which the view puts in the window; null takes it out.</summary>
    public IWebPage? Page { get; private set => Set(ref field, value); }

    /// <summary>What to install, or why this app can't show a page; null when it can.</summary>
    public string? Missing => _engine is null ? Labels.WorkshopNoEngine : _engine.Missing;

    /// <summary>True without a web engine.</summary>
    public bool IsMissing => Missing is not null;

    /// <summary>True before the first address.</summary>
    public bool IsEmpty => !IsMissing && !IsFailed && Page is null && TryIt is not { IsOpen: true };

    /// <summary>True while the web page shows, or is on its way.</summary>
    public bool IsPageShown => Page is not null && !IsFailed;

    /// <summary>True when the page could not load, or stopped.</summary>
    public bool IsFailed => FailedTitle.Length > 0;

    /// <summary>What went wrong; empty when nothing did.</summary>
    public string FailedTitle { get; private set; } = string.Empty;

    /// <summary>Why, and what to do.</summary>
    public string FailedReason { get; private set; } = string.Empty;

    /// <summary>True while a page is on its way.</summary>
    public bool IsLoading { get; private set; }

    /// <summary>The one line under the address: what loads, or what was refused; empty when there is nothing to say.</summary>
    public string Line { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when there is a line.</summary>
    public bool HasLine => Line.Length > 0;

    /// <summary>True when an address can be opened.</summary>
    public bool CanOpen => !IsMissing;

    /// <summary>True while Open is the next step; on a page that failed it is Try again.</summary>
    public bool IsOpenMain => !IsFailed && TryIt is not { IsPanelShown: true };

    /// <summary>True when there is a page to load again.</summary>
    public bool CanReload => Page is not null || IsFailed;

    /// <summary>True when there is a page to go back to.</summary>
    public bool CanGoBack { get; private set; }

    /// <summary>True when there is a page to go forward to.</summary>
    public bool CanGoForward { get; private set; }

    /// <summary>Goes to the typed address, when it is one of this computer.</summary>
    internal void Open()
    {
        if (IsMissing)
        {
            return;
        }

        if (LocalAddress.Read(AddressText) is not { } address)
        {
            Say(Labels.WorkshopNoAddress);
        }
        else if (!LocalAddress.IsLocal(address))
        {
            Say(Labels.WorkshopElsewhere(address));
        }
        else
        {
            TryIt?.Leave();   // the person shows something else now
            ForgetBootstrap();
            AddressText = _shownWords = LocalAddress.Words(address);
            _ = Go(address);
        }
    }

    /// <summary>Loads the page again; a page that failed is asked for again from the start.</summary>
    internal void Reload()
    {
        if (IsFailed && _address is { } address)
        {
            _ = Go(address);
        }
        else
        {
            Marking?.End(Labels.FaultPageWent);
            Page?.Reload();
            Second?.Reload();
        }
    }

    /// <summary>Goes one page back.</summary>
    internal void Back()
    {
        Marking?.End(Labels.FaultPageWent);
        Page?.Back();
        Second?.Back();
    }

    /// <summary>Goes one page forward.</summary>
    internal void Forward()
    {
        Marking?.End(Labels.FaultPageWent);
        Page?.Forward();
        Second?.Forward();
    }

    /// <summary>Lets the person mark a part of the page.</summary>
    internal void Mark()
    {
        if (CanMark)
        {
            _ = Marking?.Start(CancellationToken.None);
        }
    }

    /// <summary>Says whether the Workshop shows. Hidden, it holds no web page; shown again, it opens the last address.</summary>
    /// <param name="shown">Whether it shows.</param>
    internal void SetShown(bool shown)
    {
        if (_isShown == shown || _isEnding)
        {
            return;
        }

        _isShown = shown;
        if (!shown)
        {
            _asked++;
            TakeOut();
            ShowAll();
        }
        else if (_address is { } address && !IsMissing)
        {
            _ = Go(address);
        }
        else
        {
            ShowAll();   // the engine may have been installed meanwhile
        }

        if (shown)
        {
            Shown?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Says which port the running Sindri opens for other computers. It is no app to show here either, so a page that shows it goes.</summary>
    /// <param name="port">The port.</param>
    internal void SetRemotePort(int port)
    {
        _remotePort = port;
        if (Page is not null && _address is { } address && IsOwn(address))
        {
            TakeOut();
            ShowAll();
            Say(Labels.WorkshopOwn);
        }
    }

    /// <summary>Takes the web page out for good, before the window closes.</summary>
    /// <returns>A task that ends once the engine let every page go. It needs no UI thread.</returns>
    internal Task Close()
    {
        _isEnding = true;
        _asked++;
        TakeOut();
        ShowAll();
        return _closing;
    }

    // Only the newest address opens, and none once the Workshop is left.
    private async Task Go(Uri address)
    {
        if (_engine is null)
        {
            return;
        }

        var asked = ++_asked;
        var known = ReadOwnPorts?.Invoke() ?? Task.FromResult(true);
        if (!known.IsCompleted)
        {
            Line = Labels.WorkshopOpening(LocalAddress.Words(address));
            OnChanged(nameof(HasLine));
        }

        var isKnown = await known.ConfigureAwait(true);
        if (asked != _asked)
        {
            return;
        }

        if (!isKnown || IsOwn(address))
        {
            ShowAll();
            Say(isKnown ? Labels.WorkshopOwn : Labels.WorkshopConnecting);
            return;
        }

        Load(_engine, address);
    }

    private void Load(IWebEngine from, Uri address)
    {
        _address = address;
        Marking?.End(Labels.FaultPageWent);
        (FailedTitle, FailedReason) = (string.Empty, string.Empty);
        Page ??= OpenPage(from);
        Loading(address);
        ShowAll();
        Page.Go(NavigationAddress(address));
        if (_wantsTwo)
        {
            GoSecond(from, address);
            ShowAll();
        }
    }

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
