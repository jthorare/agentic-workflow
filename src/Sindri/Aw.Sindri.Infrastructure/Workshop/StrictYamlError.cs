namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>A syntax or restriction error reported by <see cref="StrictYamlReader"/>.</summary>
/// <param name="Line">1-based line number.</param>
/// <param name="Message">Why the line was refused.</param>
internal sealed record StrictYamlError(int Line, string Message);
