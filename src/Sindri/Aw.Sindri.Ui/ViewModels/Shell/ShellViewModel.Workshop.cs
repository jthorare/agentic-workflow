using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The Workshop in the shell (<see cref="ShellViewModel"/>, continued; issue 7046). It is not a tab: the palette and System's Workshop link open it.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Workshop page.</summary>
    public WorkshopPageViewModel Workshop { get; private set; }

    /// <summary>True on the Workshop.</summary>
    public bool IsWorkshop => CurrentPage == PageId.Workshop;

    private bool _windowShown = true;

    /// <summary>Says whether the window shows: a hidden window holds no web page.</summary>
    /// <param name="shown">Whether it shows.</param>
    internal void WindowShown(bool shown)
    {
        _windowShown = shown;
        ShowWorkshop();
    }

    [MemberNotNull(nameof(Workshop))]
    private void InitWorkshop(IWebEngine? engine)
    {
        Workshop = new WorkshopPageViewModel(engine, _clock, () => Health.ApiUrl());
        Workshop.Opening += (_, _) => _ = ReadRemotePort(CancellationToken.None);
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsWorkshop), StringComparison.Ordinal))
            {
                ShowWorkshop();
            }
        };
    }

    // Read at each address that opens: the port can change while Sindri runs. What can't be read leaves the last port known.
    private async Task ReadRemotePort(CancellationToken cancellationToken)
    {
        if (Health.ApiUrl() is not { } url)
        {
            return;
        }

        var status = await _api.RemoteStatus(url, cancellationToken).ConfigureAwait(true);
        if (!status.IsError)
        {
            Workshop.SetRemotePort(status.Value.RemotePort);
        }
    }

    private void ShowWorkshop() => Workshop.SetShown(IsWorkshop && _windowShown);
}
