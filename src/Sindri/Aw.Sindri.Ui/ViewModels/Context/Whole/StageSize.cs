using System.Runtime.InteropServices;

namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>The size in px the map fits into.</summary>
/// <param name="Width">The width in px, or 0 when not known.</param>
/// <param name="Height">The height in px, or 0 when not known.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct StageSize(double Width, double Height);
