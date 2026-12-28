namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>A key cap at the palette's bottom and what the key does.</summary>
/// <param name="Cap">The key.</param>
/// <param name="Does">The words.</param>
internal sealed record PaletteKeyHint(string Cap, string Does);
