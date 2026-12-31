namespace Aw.Sindri.Contracts.Workflows;

/// <summary>One finding of a 'pr-review' run, as its report step answered it.</summary>
/// <param name="Path">The file, or null when the finding names none that the change touches.</param>
/// <param name="Line">The line in the new file, or null.</param>
/// <param name="Severity">'blocking', 'issue' or 'suggestion'.</param>
/// <param name="Reason">What goes wrong and when.</param>
/// <param name="NamedPath">The file that the reviewer named, when the change doesn't touch it.</param>
/// <param name="NamedLine">The line that the reviewer named there.</param>
/// <param name="Comment">The comment the reviewer wrote for the pull request, or null.</param>
public sealed record ReviewRunFinding(string? Path, int? Line, string Severity, string Reason, string? NamedPath, int? NamedLine, string? Comment);
