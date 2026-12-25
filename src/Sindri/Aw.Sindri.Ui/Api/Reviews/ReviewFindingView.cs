namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>One finding of the saved review.</summary>
/// <param name="Severity">blocking, issue, suggestion or nit.</param>
/// <param name="Path">The changed file, or null.</param>
/// <param name="Line">The line, or null.</param>
/// <param name="Summary">One line.</param>
/// <param name="Body">The suggested comment.</param>
internal sealed record ReviewFindingView(string Severity, string? Path, int? Line, string Summary, string Body);
