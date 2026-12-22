namespace Aw.Sindri.Core.Linear;

/// <summary>The allowed actions on a Linear triage issue (#5249).</summary>
public static class LinearTriageActionKind
{
    /// <summary>Accept the issue out of triage into the team's backlog/unstarted state.</summary>
    public const string Accept = "accept";

    /// <summary>Accept the issue and start the configured bug-to-pr workflow with fenced untrusted issue data.</summary>
    public const string AcceptAndStart = "accept_and_start";

    /// <summary>Decline the issue (moves to canceled when write access is available).</summary>
    public const string Decline = "decline";

    /// <summary>Mark the issue as a duplicate.</summary>
    public const string Duplicate = "duplicate";

    /// <summary>Snooze the issue out of the triage queue until a future timestamp.</summary>
    public const string Snooze = "snooze";

    /// <summary>Add the issue as a card on the dedicated Triage board so column-bound workflows can run on it.</summary>
    public const string SendToBoard = "send_to_board";

    /// <summary>Checks whether <paramref name="action"/> is one of the supported triage actions.</summary>
    /// <param name="action">The action wire name.</param>
    /// <returns>True when supported.</returns>
    public static bool IsKnown(string? action) =>
        string.Equals(action, Accept, StringComparison.Ordinal)
        || string.Equals(action, AcceptAndStart, StringComparison.Ordinal)
        || string.Equals(action, Decline, StringComparison.Ordinal)
        || string.Equals(action, Duplicate, StringComparison.Ordinal)
        || string.Equals(action, Snooze, StringComparison.Ordinal)
        || string.Equals(action, SendToBoard, StringComparison.Ordinal);
}
