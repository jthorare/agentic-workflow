using Aw.Context.Core.Sources;

namespace Aw.Context.Core.Linear;

/// <summary>An edit to an existing project: only the fields that are set are sent. Every reference is an id the caller already resolved.</summary>
/// <param name="Name">The new name, 1 to 255 characters.</param>
/// <param name="Description">The new short summary, or null to clear it.</param>
/// <param name="LeadId">The lead's Linear user id, or null to remove the lead.</param>
/// <param name="StartDate">The planned start, or null to clear it.</param>
/// <param name="TargetDate">The planned end, or null to clear it.</param>
public sealed record LinearProjectChange(
    LinearFieldChange<string> Name = default,
    LinearFieldChange<string?> Description = default,
    LinearFieldChange<ExternalId?> LeadId = default,
    LinearFieldChange<DateOnly?> StartDate = default,
    LinearFieldChange<DateOnly?> TargetDate = default)
{
    /// <summary>The project as the caller read it before this change. When it is given, a field this change sets that Linear has moved to another value since is not sent over: the edit ends as <see cref="LinearProjectWriteConflict"/>.</summary>
    public LinearProjectView? Seen { get; init; }

    /// <summary>Whether sending this change would replace a value somebody put in Linear after <see cref="Seen"/> was read.</summary>
    /// <param name="now">The project as Linear has it.</param>
    /// <returns>False when <see cref="Seen"/> is not given.</returns>
    public bool Overwrites(LinearProjectView now)
    {
        ArgumentNullException.ThrowIfNull(now);
        return Seen is { } seen
            && (Moved(Name, seen.Name, now.Name)
                || MovedText(Description, seen.Description, now.Description)
                || Moved(LeadId, seen.LeadId, now.LeadId)
                || Moved(StartDate, seen.StartDate, now.StartDate)
                || Moved(TargetDate, seen.TargetDate, now.TargetDate));
    }

    // a field somebody else brought to the very value this change sends loses nothing
    private static bool Moved<T>(LinearFieldChange<T> field, T seen, T now) =>
        field.IsSet && !EqualityComparer<T>.Default.Equals(seen, now) && !EqualityComparer<T>.Default.Equals(field.Value, now);

    // why: Linear answers a cleared description as ""
    private static bool MovedText(LinearFieldChange<string?> field, string? seen, string? now) =>
        field.IsSet && !string.Equals(seen ?? "", now ?? "", StringComparison.Ordinal) && !string.Equals(field.Value ?? "", now ?? "", StringComparison.Ordinal);

    /// <summary>True when no field is set: there is nothing to send.</summary>
    public bool IsEmpty => !(Name.IsSet || Description.IsSet || LeadId.IsSet || StartDate.IsSet || TargetDate.IsSet);
}
