using Avalonia.Controls.ApplicationLifetimes;

namespace Aw.Sindri.Ui.Views;

/// <summary>Thin internal seam over Avalonia's [NotClientImplementable] <see cref="IActivatableLifetime"/> so <see cref="AppLifetime"/> activation wiring is unit-testable.</summary>
internal interface IActivationSource
{
    /// <summary>Raised when the OS reopens the app or opens a registered protocol URI.</summary>
    public event EventHandler<ActivatedEventArgs>? Activated;
}
