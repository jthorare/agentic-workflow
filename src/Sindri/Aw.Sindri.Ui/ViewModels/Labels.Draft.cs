namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of the drafted workshop file (parity row 119).</summary>
internal static partial class Labels
{
    public const string DraftFile = "Draft it from the repo's files";

    public const string DraftSave = "Save the file";

    public const string DraftDrop = "Don't save";

    internal const string DraftTitle = "This is the drafted file";

    internal const string DraftSaved = "Saved. Nothing has run.";

    internal const string DraftChanged = "The repo's files changed, so the draft changed. Read it again.";

    internal const string DraftNothing = "Nothing in this repo says how its app starts, so there is no draft.";

    internal static string DraftFrom(string files) => "Read from " + files + ". Nothing is written yet.";
}
