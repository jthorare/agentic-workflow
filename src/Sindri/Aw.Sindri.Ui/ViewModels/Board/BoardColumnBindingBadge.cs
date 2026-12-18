namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Compact workflow pill rendered in a board column header when an active binding is attached to that column (issue 5524).</summary>
/// <param name="Label">Short pill label, e.g. "⚡ bug-to-pr".</param>
/// <param name="Tooltip">Detailed hover tooltip naming trigger, workflow and optional destination.</param>
internal sealed record BoardColumnBindingBadge(string Label, string Tooltip);
