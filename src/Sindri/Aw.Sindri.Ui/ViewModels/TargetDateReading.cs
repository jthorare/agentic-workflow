using System.Runtime.InteropServices;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>What a typed date box read as (#3244): the parsed date, its ISO form, the human preview under the box, or the error.</summary>
/// <param name="Date">The parsed date, or null when the box is empty or unreadable.</param>
/// <param name="Iso">The date as yyyy-MM-dd, or null when empty or unreadable.</param>
/// <param name="Preview">The read date ("Sat 5 Dec 2026"), or empty when empty or unreadable.</param>
/// <param name="Error">Why the text couldn't be read, or empty when empty or valid.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct TargetDateReading(DateOnly? Date, string? Iso, string Preview, string Error)
{
    /// <summary>True when the box is empty or read as a date.</summary>
    internal bool IsValid => string.IsNullOrEmpty(Error);
}
