using System.Runtime.InteropServices;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>Where a part stands, as fractions of the page's window, so it fits the layer over the page at any zoom.</summary>
/// <param name="Left">Its left edge.</param>
/// <param name="Top">Its top edge.</param>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct PartBox(double Left, double Top, double Width, double Height);
