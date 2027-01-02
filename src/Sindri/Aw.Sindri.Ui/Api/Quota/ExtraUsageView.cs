namespace Aw.Sindri.Ui.Api.Quota;

/// <summary>One launch at the daily cap.</summary>
/// <param name="LaunchId">LaunchId, as served.</param>
/// <param name="Session">Session: provider/id, or null when no live session is known.</param>
/// <param name="Name">Name: the session's title, its card or workflow, else its ref.</param>
/// <param name="State">State: Asking, Unanswered, Paused, Fallback or Approved.</param>
/// <param name="NeededMicroUsd">NeededMicroUsd: the most the refused request can cost, in millionths of a dollar.</param>
/// <param name="MaxMicroUsd">MaxMicroUsd: what the owner approved for one request, or null.</param>
/// <param name="AskedAt">AskedAt, as served.</param>
/// <param name="ExpiresAt">ExpiresAt: when the time to answer is over.</param>
/// <param name="FallbackLockedBy">FallbackLockedBy: why no other agent can take the work over, or null.</param>
internal sealed record ExtraUsageView(
    string LaunchId, string? Session, string Name, string State, long NeededMicroUsd, long? MaxMicroUsd,
    DateTimeOffset AskedAt, DateTimeOffset ExpiresAt, string? FallbackLockedBy)
{
    /// <summary>The state of an ask nobody answered yet.</summary>
    internal const string Asking = "Asking";

    /// <summary>The state of an ask whose time ran out.</summary>
    internal const string Unanswered = "Unanswered";

    /// <summary>The state of a launch the owner paused.</summary>
    internal const string Paused = "Paused";

    /// <summary>The state of a launch whose next request may pass the cap.</summary>
    internal const string Approved = "Approved";

    /// <summary>The state of a launch whose work another agent takes over.</summary>
    internal const string Fallback = "Fallback";
}
