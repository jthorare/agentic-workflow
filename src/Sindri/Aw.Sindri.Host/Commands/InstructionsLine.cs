namespace Aw.Sindri.Host.Commands;

/// <summary>The words of one 'sindri instructions' line.</summary>
internal sealed record InstructionsLine(bool Set, string? Board, string? Text, bool Stdin, bool Json, bool NoStart);
