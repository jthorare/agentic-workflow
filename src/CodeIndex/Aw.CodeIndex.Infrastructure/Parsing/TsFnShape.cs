using System.Runtime.InteropServices;

namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>Where an arrow or function expression sits: its '(' (or its one bare parameter), the last token of its head and the last of its body.</summary>
/// <param name="ParamsOpen">The '(' of the parameters, or -1.</param>
/// <param name="BareParam">The token of the single parameter of 'x =&gt; ...', or -1.</param>
/// <param name="HeadEnd">The last token before the body.</param>
/// <param name="End">The last token of the body, inclusive.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct TsFnShape(int ParamsOpen, int BareParam, int HeadEnd, int End);
