namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): what the Delete confirm remembers per workflow (#4593).</summary>
internal sealed partial class WorkflowsPageViewModel
{
    // the workflows whose delete is on the way. One delete never turns off another workflow's Delete (#4593)
    private readonly HashSet<string> _deleting = new(StringComparer.Ordinal);

    /// <summary>True while the open workflow's delete is on the way: the red button shows "Deleting…" and is off, and a second press does nothing.</summary>
    public bool IsDeleting => _deleting.Contains(Runs.Slug);

    private void SetDeleting(string slug, bool deleting)
    {
        _ = deleting ? _deleting.Add(slug) : _deleting.Remove(slug);
        NotifyDeleting();
    }

    private void NotifyDeleting()
    {
        OnChanged(nameof(IsDeleting));
        OnChanged(nameof(DeleteYesText));
        OnChanged(nameof(CanConfirmDelete));
    }
}
