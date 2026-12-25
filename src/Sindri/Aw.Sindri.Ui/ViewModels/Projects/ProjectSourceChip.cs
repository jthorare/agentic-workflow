namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>One chip of a project sheet's typed sources (#4569): a branch line, or an item's title with its id as tooltip (the bare id when not found).</summary>
/// <param name="Text">What the chip shows.</param>
/// <param name="Tooltip">The chip's tooltip (the item's ITM- id), or null for a branch or a missing item.</param>
internal sealed record ProjectSourceChip(string Text, string? Tooltip = null);
