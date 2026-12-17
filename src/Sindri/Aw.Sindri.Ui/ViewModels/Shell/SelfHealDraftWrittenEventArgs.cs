namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>A self-heal draft was written while the app was open (#5152).</summary>
/// <param name="folder">The drafts folder, as the status served it.</param>
internal sealed class SelfHealDraftWrittenEventArgs(string folder) : EventArgs
{
    /// <summary>The drafts folder.</summary>
    internal string Folder { get; } = folder;
}
