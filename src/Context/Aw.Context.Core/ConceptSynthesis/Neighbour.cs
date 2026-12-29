using System.Runtime.InteropServices;

namespace Aw.Context.Core.ConceptSynthesis;

/// <summary>One near row of a record.</summary>
/// <param name="Row">The row.</param>
/// <param name="Score">The cosine.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct Neighbour(int Row, float Score);
