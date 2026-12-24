using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Linear;

/// <summary>The configuration and deduplication state needed by <see cref="OnCallIntakeRules"/> (#5249).</summary>
/// <param name="Settings">The profile's 'boards.triage' block, or null when unconfigured.</param>
/// <param name="Viewer">The connected Linear viewer's immutable user ID (fallback when <see cref="BoardTriageSettings.Assignee"/> is null).</param>
/// <param name="ProfileRepos">The repository names configured in the Sindri profile.</param>
/// <param name="Baselined">True once the initial backlog baseline has been recorded; false skips backlog items.</param>
/// <param name="SeenDeliveries">Delivery keys already acted on so duplicate polls never start a second run.</param>
public sealed record OnCallIntakeContext(
    BoardTriageSettings? Settings,
    string? Viewer,
    IReadOnlyList<string> ProfileRepos,
    bool Baselined,
    IReadOnlySet<string> SeenDeliveries);
