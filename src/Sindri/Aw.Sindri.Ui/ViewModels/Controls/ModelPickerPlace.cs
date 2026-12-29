namespace Aw.Sindri.Ui.ViewModels.Controls;

/// <summary>Where a model picker sits: the agent that answers there, as last read.</summary>
/// <param name="Key">The place itself, such as a card's id; another key is another place.</param>
/// <param name="Agent">The wire id of the agent there; empty when none is known.</param>
/// <param name="Model">Its model, or null when it is not known.</param>
/// <param name="Mark">Changes when another conversation sits there or a start failed there.</param>
/// <param name="Locked">Why the agent can't be switched now, or null.</param>
internal sealed record ModelPickerPlace(string Key, string Agent, string? Model = null, string Mark = "", string? Locked = null);
