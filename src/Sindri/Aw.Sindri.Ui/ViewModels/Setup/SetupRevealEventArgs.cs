namespace Aw.Sindri.Ui.ViewModels.Setup;

/// <summary>Settings was opened: at its top, at the checklist when the way in names setup, or at one step when a person pressed Continue.</summary>
internal sealed class SetupRevealEventArgs : EventArgs
{
    internal SetupRevealEventArgs(string? stepId, bool atChecklist)
    {
        StepId = stepId;
        AtChecklist = atChecklist;
    }

    /// <summary>The step to bring into view, or null for none.</summary>
    internal string? StepId { get; }

    /// <summary>Whether the way in names setup (G U, the setup link, Home's line); any other shows Settings from its top.</summary>
    internal bool AtChecklist { get; }
}
