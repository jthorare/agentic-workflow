namespace Aw.Sindri.Ui.ViewModels.Controls;

/// <summary>What a person picked in <see cref="ModelPickerViewModel"/>: an agent (empty for "The order decides") and an optional model.</summary>
/// <param name="Agent">The picked agent's wire id, or empty to leave the agent to Sindri's order.</param>
/// <param name="Model">The picked model's id, or null for the agent's default.</param>
internal sealed record ModelPickerSelection(string Agent, string? Model = null);
