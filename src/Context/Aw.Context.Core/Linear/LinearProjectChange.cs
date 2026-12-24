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
    /// <summary>True when no field is set: there is nothing to send.</summary>
    public bool IsEmpty => !(Name.IsSet || Description.IsSet || LeadId.IsSet || StartDate.IsSet || TargetDate.IsSet);
}
