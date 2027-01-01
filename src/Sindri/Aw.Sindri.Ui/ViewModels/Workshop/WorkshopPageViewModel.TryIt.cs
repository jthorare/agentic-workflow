namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The Workshop page (continued): the app that "Try it" started (issue 7050).</summary>
internal sealed partial class WorkshopPageViewModel
{
    /// <summary>"Try it" on a card (issue 7050), or null when nobody can start an app.</summary>
    public TryItViewModel? TryIt
    {
        get;
        init
        {
            field = value;
            value?.PropertyChanged += (_, _) =>
            {
                OnChanged(nameof(IsEmpty));
                OnChanged(nameof(IsOpenMain));
            };
        }
    }

    private const string BootstrapPath = "/_sindri/bootstrap";

    private Uri? _bootstrap;
    private bool _bootstrapped;
    private bool _bootstrapPending;

    /// <summary>Shows the page of an app that "Try it" started; while the Workshop is hidden it opens when it shows again.</summary>
    /// <param name="target">The app's visible URL and optional proxy bootstrap URL.</param>
    internal void ShowApp(WorkshopPageTarget target)
    {
        if (LocalAddress.Read(target.Url) is not { } address || !LocalAddress.IsLocal(address))
        {
            return;
        }

        var bootstrap = ParseBootstrap(address, target.BootstrapUrl);
        if (!Equals(_bootstrap, bootstrap))
        {
            _bootstrap = bootstrap;
            ResetBootstrapped();
        }

        _address = address;
        AddressText = _shownWords = LocalAddress.Words(address);
        if (_isShown && !IsMissing)
        {
            _ = Go(address);
        }
    }

    /// <summary>Takes the page away and forgets its address.</summary>
    internal void Clear()
    {
        _asked++;
        ForgetBootstrap();
        _wantsTwo = false;
        TakeOut();
        _address = null;
        AddressText = _shownWords = string.Empty;
        ShowAll();
    }

    private void ForgetBootstrap()
    {
        _bootstrap = null;
        ResetBootstrapped();
    }

    private void ResetBootstrapped()
    {
        _bootstrapped = false;
        _bootstrapPending = false;
    }

    private void ResetBootstrapIfPending(Uri? address)
    {
        if (_bootstrapPending || IsBootstrapAddress(address))
        {
            ResetBootstrapped();
        }
    }

    private Uri NavigationAddress(Uri address)
    {
        if (_bootstrap is { } bootstrap && !_bootstrapped && SameOrigin(address, bootstrap))
        {
            _bootstrapped = true;
            _bootstrapPending = true;
            return bootstrap;
        }

        return address;
    }

    private static Uri? ParseBootstrap(Uri frontDoor, string? raw) =>
        !string.IsNullOrWhiteSpace(raw)
        && LocalAddress.Read(raw) is { } uri
        && LocalAddress.IsLocal(uri)
        && SameOrigin(frontDoor, uri)
        && IsBootstrapAddress(uri)
            ? uri
            : null;

    private static bool SameOrigin(Uri left, Uri right) =>
        string.Equals(left.Scheme, right.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(left.Host, right.Host, StringComparison.OrdinalIgnoreCase)
        && left.Port == right.Port;

    private static bool IsBootstrapAddress(Uri? address) =>
        address is not null && string.Equals(address.AbsolutePath, BootstrapPath, StringComparison.OrdinalIgnoreCase);

    private static Uri? SanitizeAddress(Uri? address) =>
        address is not null && IsBootstrapAddress(address)
            ? new UriBuilder(address.Scheme, address.Host, address.Port, "/").Uri
            : address;
}
