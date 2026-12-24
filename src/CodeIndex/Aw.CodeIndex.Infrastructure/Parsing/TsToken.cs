using System.Runtime.InteropServices;

namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>One token of a TypeScript or JavaScript file.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Text">Its source text.</param>
/// <param name="Start">Its first character offset.</param>
/// <param name="End">The offset after its last character.</param>
/// <param name="Line">The 1-based line it starts on.</param>
/// <param name="EndLine">The 1-based line it ends on.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct TsToken(TsTokenKind Kind, string Text, int Start, int End, int Line, int EndLine);
