using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>The My work scope picker (<see cref="LinearWorkViewModel"/>, continued; #5258): My work (assigned or led projects), Assigned to me, or Projects I lead, remembered in preferences.</summary>
internal sealed partial class LinearWorkViewModel
{
    /// <summary>The scope drop-down in column 0 of the filter row (My work, Assigned to me, Projects I lead).</summary>
    public LinearFilterViewModel Scope { get; }

    /// <summary>The active scope wire token: <see cref="UiPreferences.ScopeMyWork"/>, <see cref="UiPreferences.ScopeAssigned"/> or <see cref="UiPreferences.ScopeProjects"/>.</summary>
    internal string ActiveScope => Scope.Value ?? UiPreferences.ScopeMyWork;

    /// <summary>Picks a scope and remembers it; reloads the list while Linear is shown.</summary>
    /// <param name="scope">The scope value (<see cref="UiPreferences.ScopeMyWork"/>, <see cref="UiPreferences.ScopeAssigned"/> or <see cref="UiPreferences.ScopeProjects"/>).</param>
    internal void PickScope(string scope) =>
        Scope.Pick(string.Equals(scope, UiPreferences.ScopeMyWork, StringComparison.Ordinal) ? null : scope);

    private LinearFilterViewModel BuildScope()
    {
        var scope = new LinearFilterViewModel("scope", Labels.LinearScopeLabel, Labels.LinearScopeMyWork);
        scope.Offer(UiPreferences.ScopeAssigned, Labels.LinearScopeAssigned, rank: 0);
        scope.Offer(UiPreferences.ScopeProjects, Labels.LinearScopeProjects, rank: 1);
        scope.Picked += OnScopePicked;
        return scope;
    }

    private void ApplyStoredScope(string scope)
    {
        Scope.PickQuiet(string.Equals(scope, UiPreferences.ScopeMyWork, StringComparison.Ordinal) ? null : scope);
        Mine.SetHeading(Labels.LinearScopeHeading(ActiveScope));
    }

    private void OnScopePicked(object? sender, EventArgs e)
    {
        var scope = ActiveScope;
        Mine.SetHeading(Labels.LinearScopeHeading(scope));
        _ = _preferences.Update(p => p with { LinearScope = scope });
        _selectWhenShown = null;
        Reload();
    }
}
