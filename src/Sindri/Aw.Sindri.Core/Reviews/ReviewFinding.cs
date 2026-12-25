namespace Aw.Sindri.Core.Reviews;

/// <summary>One open finding of the pull request's saved review (skills/_shared/review-file.md).</summary>
/// <param name="Severity">blocking, issue, suggestion or nit.</param>
/// <param name="Path">The changed file, or null.</param>
/// <param name="Line">The line in the new version of the file, or null.</param>
/// <param name="Summary">One line.</param>
/// <param name="Body">The suggested comment, markdown.</param>
public sealed record ReviewFinding(string Severity, string? Path, int? Line, string Summary, string Body);
