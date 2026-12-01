namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>Which revision a failed run walked and which newer one the page shows, for the failure card's revision line and "Run revision N" button (#4787).</summary>
/// <param name="Walked">The revision the run walked; a re-run keeps it.</param>
/// <param name="Newer">The revision the page shows when it is newer than <paramref name="Walked"/>, else null.</param>
/// <param name="StartNewer">Starts a fresh run of <paramref name="Newer"/> and opens it; null shows no such button.</param>
/// <param name="HasLaterEdits">True when a revision newer than <paramref name="Walked"/> is saved, whether or not the page can start it (a paused workflow can't): the caption warns a re-run leaves those edits out (#4825).</param>
internal sealed record RerunRevision(int Walked, int? Newer = null, Func<CancellationToken, Task>? StartNewer = null, bool HasLaterEdits = false)
{
    /// <summary>The call behind the newer-revision button; null when there is no newer revision or nothing to start it.</summary>
    internal Func<CancellationToken, Task>? Start => Newer is null ? null : StartNewer;

    /// <summary>The line under the re-run button.</summary>
    internal string NoteText => Labels.WfRerunKeepsRevision(Walked);

    /// <summary>The newer-revision button's words; empty with no such button.</summary>
    internal string NewerText => Start is not null && Newer is { } newer ? Labels.WfRunNewerRevision(newer) : string.Empty;
}
