namespace Aw.Context.Core.Linear;

/// <summary>Nothing was sent: Linear has another value than <see cref="LinearProjectChange.Seen"/> in a field the edit sets.</summary>
/// <param name="Now">The project as Linear has it.</param>
public sealed record LinearProjectWriteConflict(LinearProjectView Now) : LinearProjectWriteOutcome;
