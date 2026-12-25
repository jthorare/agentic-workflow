namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>Shared project state and origin capability rules (#2962, #2964): one allowlist across sheet, row actions, keys, and palette.</summary>
internal static class ProjectCapabilities
{
    internal static bool IsFinished(string? state) =>
        string.Equals(state, "done", StringComparison.Ordinal) || string.Equals(state, "canceled", StringComparison.Ordinal) || string.Equals(state, "cancelled", StringComparison.Ordinal);

    internal static bool IsOwned(string origin, bool hidden) =>
        !hidden && (string.Equals(origin, "attached", StringComparison.Ordinal) || string.Equals(origin, "handMade", StringComparison.Ordinal));

    internal static bool CanEditName(string origin, bool hidden) => !hidden && string.Equals(origin, "handMade", StringComparison.Ordinal);

    internal static bool CanHide(string origin, bool hidden) => !hidden && string.Equals(origin, "led", StringComparison.Ordinal);

    internal static bool CanUnhide(bool hidden) => hidden;

    internal static bool CanEditNotes(string origin, bool hidden) => IsOwned(origin, hidden) || CanHide(origin, hidden);
}
