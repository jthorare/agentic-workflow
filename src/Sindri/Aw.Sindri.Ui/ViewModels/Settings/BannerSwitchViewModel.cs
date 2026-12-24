using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Settings;

/// <summary>
/// The switch for the banner that says something waits (issue 3026). Sindri holds the setting, so the row shows only once Sindri has answered; an older
/// Sindri has no such setting and draws no row. A change that fails puts the switch back and says why.
/// </summary>
/// <param name="url">The running Sindri's address, or null while there is none.</param>
/// <param name="api">The API.</param>
/// <param name="clock">The time between reads.</param>
internal sealed class BannerSwitchViewModel(Func<Uri?> url, ISindriApi api, TimeProvider clock) : ObservableObject
{
    private bool _on;
    private bool _busy;

    public string Label { get; } = Labels.Banners;

    public string Note { get; } = Labels.BannersNote;

    public bool IsAvailable { get; private set; }

    public string ErrorText { get; private set; } = string.Empty;

    public bool HasError => ErrorText.Length > 0;

    public bool IsOn
    {
        get => _on;
        set
        {
            if (value != _on && !_busy)
            {
                _ = Change(value, CancellationToken.None);
            }
        }
    }

    internal async Task Refresh(CancellationToken cancellationToken)
    {
        if (url() is not { } address || _busy)
        {
            return;
        }

        var read = await api.Banners(address, cancellationToken).ConfigureAwait(true);
        if (read.IsSuccess && !_busy)
        {
            _on = read.Value.Banners;
            IsAvailable = true;
            Notify();
        }
    }

    internal Task Watch(Func<bool> shown, CancellationToken cancellationToken) => clock is null ? throw new InvalidOperationException() : Task.CompletedTask;

    internal async Task Change(bool on, CancellationToken cancellationToken)
    {
        if (url() is not { } address)
        {
            Notify();   // the control flipped itself: put it back
            return;
        }

        (_busy, _on, ErrorText) = (true, on, string.Empty);
        Notify();
        var written = await api.SetBanners(address, on, cancellationToken).ConfigureAwait(true);
        (_busy, _on, ErrorText) = written.IsSuccess ? (false, written.Value.Banners, string.Empty) : (false, !on, written.Error.Message);
        Notify();
    }

    private void Notify()
    {
        OnChanged(nameof(IsOn));
        OnChanged(nameof(IsAvailable));
        OnChanged(nameof(ErrorText));
        OnChanged(nameof(HasError));
    }
}
