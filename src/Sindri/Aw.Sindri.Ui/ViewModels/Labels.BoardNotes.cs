namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the card title label, the notes save button and state.</summary>
internal static partial class Labels
{
    /// <summary>Detail panel Title field label.</summary>
    internal const string BoardDetailTitle = "Title";

    /// <summary>Why a title box is read-only.</summary>
    internal const string BoardDetailTitleFromIssue = "This title comes from the Linear issue. Rename it there.";

    /// <summary>Button to save the card's notes.</summary>
    internal const string BoardNotesSave = "Save notes";

    /// <summary>Status shown when the card's notes match what Sindri has.</summary>
    internal const string BoardNotesSaved = "Saved";

    /// <summary>Status shown when the card's notes differ from what Sindri has.</summary>
    internal const string BoardNotesUnsaved = "Not saved yet";
}
