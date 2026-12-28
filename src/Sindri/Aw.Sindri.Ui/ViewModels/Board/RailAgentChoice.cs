namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One line of the rail's list of agents.</summary>
/// <param name="Id">The wire id.</param>
/// <param name="Label">The name, with the reason when it can't be picked.</param>
/// <param name="Enabled">Whether it can be picked.</param>
internal sealed record RailAgentChoice(string Id, string Label, bool Enabled);
