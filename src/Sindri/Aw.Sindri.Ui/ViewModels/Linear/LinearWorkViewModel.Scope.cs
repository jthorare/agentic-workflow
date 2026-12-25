using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>The My work scope picker (<see cref="LinearWorkViewModel"/>, continued; #5258).</summary>
internal sealed partial class LinearWorkViewModel
{
    /// <summary>The scope drop-down in column 0 of the filter row (My work, Assigned to me, Projects I lead).</summary>
    public LinearFilterViewModel Scope { get; } = new("scope");

    /// <summary>The active scope wire token.</summary>
    internal string ActiveScope => Scope.Value ?? UiPreferences.ScopeMyWork;

    /// <summary>Picks a scope and remembers it; reloads the list while Linear is shown.</summary>
    /// <param name="scope">The scope value.</param>
    internal void PickScope(string scope) => Scope.Pick(scope);
}
