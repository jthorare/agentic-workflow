namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The Rex block a read-only pane's Open in Rex button acts on.</summary>
internal sealed class TerminalRexEventArgs(string block) : EventArgs
{
    /// <summary>The Rex block id.</summary>
    public string Block { get; } = block;
}
