using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>Why a running agent's terminal takes no line: one cause, and what the person can do about it (issue 6827).</summary>
internal static class TerminalInputWords
{
    internal static string Of(TerminalInput input, IReadOnlyList<string>? attach) => throw new NotSupportedException();
}
