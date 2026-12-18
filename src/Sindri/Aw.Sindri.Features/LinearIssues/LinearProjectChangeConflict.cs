namespace Aw.Sindri.Features.LinearIssues;

/// <summary>409 of the project edit route: Linear changed fields since the form opened; nothing was sent.</summary>
/// <param name="Fields">The fields that differ.</param>
/// <param name="Project">The project as Linear has it now.</param>
internal sealed record LinearProjectChangeConflict(IReadOnlyList<LinearFieldConflict> Fields, LinearProjectWriteView Project);
