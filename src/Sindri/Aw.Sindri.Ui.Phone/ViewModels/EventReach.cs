namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Which events change nothing a page shows, by how their type starts. Only what is known to be unrelated is named: a type that a newer Sindri adds reads
/// the page again.
/// </summary>
internal static class EventReach
{
    // On no page of the phone. A heartbeat comes every few seconds for as long as Sindri runs.
    private static readonly string[] _nowhere =
        ["service.heartbeat", "codeindex.", "context.map.", "context.sources.", "context.model.", "scoping.", "canvas.", "recipe.", "project.", "job.progress"];

    private static readonly string[] _notOnBoards = ["home.", "connection.", "context.", "setup.", "job."];

    private static readonly string[] _notInNeedsYou = ["home.", "model."];

    // The rows of Home, and the services that read the agents and their limits. Nothing else changes a figure of Usage.
    private static readonly string[] _usage = ["home.", "service.ran"];

    /// <summary>Tells whether an event can change any page.</summary>
    /// <param name="type">The event's type.</param>
    /// <returns>False when it is known to change none.</returns>
    internal static bool Any(string type) => !Starts(type, _nowhere);

    /// <summary>Tells whether an event can change the boards.</summary>
    /// <param name="type">The event's type.</param>
    /// <returns>False when it is known not to.</returns>
    internal static bool Boards(string type) => Any(type) && !Starts(type, _notOnBoards);

    /// <summary>Tells whether an event can change what waits for the person.</summary>
    /// <param name="type">The event's type.</param>
    /// <returns>False when it is known not to.</returns>
    internal static bool NeedsYou(string type) => Any(type) && !Starts(type, _notInNeedsYou);

    /// <summary>Tells whether an event can change the usage.</summary>
    /// <param name="type">The event's type.</param>
    /// <returns>True for the few that can.</returns>
    internal static bool Usage(string type) => Starts(type, _usage);

    private static bool Starts(string type, string[] with) => Array.Exists(with, w => type.StartsWith(w, StringComparison.Ordinal));
}
