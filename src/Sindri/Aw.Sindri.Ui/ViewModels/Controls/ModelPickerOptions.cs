namespace Aw.Sindri.Ui.ViewModels.Controls;

/// <summary>How a <see cref="ModelPickerViewModel"/> builds its list: agent-only (the default) or agent plus models with an optional empty choice.</summary>
/// <param name="PickModel">True to offer each agent's models as selectable rows under the agent's group.</param>
/// <param name="EmptyLabel">When set, shows this label when no agent is picked and offers it as the first row to clear the choice.</param>
internal sealed record ModelPickerOptions(bool PickModel = false, string? EmptyLabel = null);
