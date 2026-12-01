namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>One label on an edge, and where it is to be drawn.</summary>
/// <param name="Style">How its edge is drawn and the label's words.</param>
/// <param name="X">The label's centre, world x.</param>
/// <param name="Y">The label's centre, world y.</param>
/// <param name="Width">The label's measured width, world units (#4677).</param>
/// <param name="Height">The label's measured height, world units (#4677).</param>
internal sealed record WholePill(WholeEdgeStyle Style, double X, double Y, double Width = 0, double Height = 0);
