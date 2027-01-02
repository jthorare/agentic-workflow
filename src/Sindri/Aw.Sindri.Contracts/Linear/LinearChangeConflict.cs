namespace Aw.Sindri.Contracts.Linear;

/// <summary>409 SND-LINEAR-409 of the change route: Linear changed the fields since the sheet opened, or the sheet's text left something of Linear's out; nothing was sent.</summary>
/// <param name="ChangedAt">When Linear changed it ("ENG-12 changed in Linear at 10:01").</param>
/// <param name="Fields">The fields that differ.</param>
/// <param name="Issue">The live read.</param>
/// <param name="LeftOut">The fields ('title', 'description') nobody changed, of which the sheet's text left something out; null when Linear changed a field.</param>
public sealed record LinearChangeConflict(
    DateTimeOffset ChangedAt,
    IReadOnlyList<LinearFieldConflict> Fields,
    LinearIssueOne Issue,
    string? LeftOut = null) : LinearWriteOutcome;
