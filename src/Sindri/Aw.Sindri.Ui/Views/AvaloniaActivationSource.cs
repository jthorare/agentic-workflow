using Avalonia.Controls.ApplicationLifetimes;

namespace Aw.Sindri.Ui.Views;

/// <summary>Adapts Avalonia's <see cref="IActivatableLifetime"/> to <see cref="IActivationSource"/>.</summary>
/// <param name="lifetime">Avalonia's OS activation lifetime.</param>
internal sealed class AvaloniaActivationSource(IActivatableLifetime lifetime) : IActivationSource
{
    public event EventHandler<ActivatedEventArgs>? Activated
    {
        add => lifetime.Activated += value;
        remove => lifetime.Activated -= value;
    }
}
