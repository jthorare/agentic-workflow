using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>
/// The Projects page's keys (<see cref="ProjectsPageViewModel"/>, continued; issue 3717 key map): 1 to 4 show a view, O opens the Sort menu, B the Group menu,
/// J / K (and the arrows, from the view) walk the rows and Enter opens the selected row's sheet. The shell passes them only while Projects is the page and
/// focus is not in the sheet or a field; the app-wide G chord, C and N stay the shell's.
/// </summary>
internal sealed partial class ProjectsPageViewModel
{
    /// <summary>A key asked for the Sort or the Group menu: the view opens it.</summary>
    internal event EventHandler<ProjectMenuRequestedEventArgs>? MenuRequested;
    internal event EventHandler<ProjectOpenRequestedEventArgs>? EditNotesRequested;
    internal event EventHandler<ProjectOpenRequestedEventArgs>? RemoveRequested;
    internal event EventHandler<ValueEventArgs<string>>? AnnouncementRequested;
    internal event EventHandler<ProjectDoneEventArgs>? RowDone;

    public ProjectRowActionViewModel RowAction { get; private set; }
    public LinkLaunch LinkLaunch { get; private set; }
    internal ProjectCardViewModel? SelectedCard => SelectedId is null ? null : InReadingOrder().FirstOrDefault(c => string.Equals(c.Id, SelectedId, StringComparison.Ordinal));
    internal IReadOnlyList<ProjectCardViewModel> NonHiddenProjects() => _list is null ? [] : [.. _list.Projects.Concat(_list.Finished).Select(c => CardOf(c.Id)).OfType<ProjectCardViewModel>().DistinctBy(static c => c.Id, StringComparer.Ordinal)];
    internal bool IsHiddenCard(string id) => _list?.Hidden.Any(c => string.Equals(c.Id, id, StringComparison.Ordinal)) == true;

    // Events re-read only while the page is shown, so what another page asks about reads again. A newer read supersedes an older one.
    internal void ReadWhileAway() { if (!IsActive && _url is { } url) { CatchUp = CatchUpRead(url, CancellationToken.None); } }

    internal bool EscapeAction()
    {
        if (!RowAction.IsOpen) { return false; }
        RowAction.Close();
        return true;
    }

    /// <summary>One single key on the page.</summary>
    /// <param name="key">"1" to "4", "O", "B", "/", "J", "K", "Enter", "S", "H", "E", "Shift+O", "Delete" or "Back".</param>
    /// <returns>True when the key was used.</returns>
    internal bool Press(string key) => key switch
    {
        "1" => Viewed(ProjectView.NeedsMe),
        "2" => Viewed(ProjectView.MyWork),
        "3" => Viewed(ProjectView.All),
        "4" => Viewed(ProjectView.Triage),
        "O" => Asked(ProjectMenu.Sort),
        "B" => Asked(ProjectMenu.Group),
        "/" => AskedForSearch(),
        "J" => Move(1),
        "K" => Move(-1),
        "Enter" => Opened(),
        _ => PressRowAction(key),
    };

    [MemberNotNull(nameof(RowAction), nameof(LinkLaunch))]
    private void InitRowActions(ILauncher? launcher)
    {
        LinkLaunch = new LinkLaunch(launcher ?? NullLauncher.Instance);
        RowAction = new ProjectRowActionViewModel(_api, () => _url, OnRowStateSaved, OnRowHideDone);
        RowAction.Closed += (_, e) => FocusRequested?.Invoke(this, FocusIfVisible(e.Value));
        RowAction.SelectionAnnounced += (_, e) => Say(e.Value);
    }

    private bool PressRowAction(string key) => SelectedCard is { } card && (
        string.Equals(key, "S", StringComparison.Ordinal) ? OpenStatePicker(card)
        : string.Equals(key, "H", StringComparison.Ordinal) ? OpenHideConfirm(card)
        : string.Equals(key, "E", StringComparison.Ordinal) ? RequestSheetAction(card, EditNotesRequested, editNotes: true)
        : string.Equals(key, "Shift+O", StringComparison.Ordinal) ? OpenLink(card)
        : IsRemoveKey(key) && RequestSheetAction(card, RemoveRequested, editNotes: false));

    private static bool IsRemoveKey(string key) => string.Equals(key, "Delete", StringComparison.Ordinal) || string.Equals(key, "Back", StringComparison.Ordinal);

    internal bool OpenStatePicker(ProjectCardViewModel card)
    {
        if (RowAction.IsSaving) { return false; }
        RowAction.OpenState(card.Card, IsHiddenCard(card.Id));
        Say(RowAction.IsLinearOwnedState ? RowAction.Message : RowAction.Heading);
        return true;
    }

    internal bool OpenHideConfirm(ProjectCardViewModel card)
    {
        if (!RowAction.OpenHideConfirm(card.Card, IsHiddenCard(card.Id))) { return false; }
        Say(RowAction.Heading);
        return true;
    }

    private bool RequestSheetAction(ProjectCardViewModel card, EventHandler<ProjectOpenRequestedEventArgs>? asked, bool editNotes)
    {
        var hidden = IsHiddenCard(card.Id);
        var allowed = editNotes ? ProjectCapabilities.CanEditNotes(card.Card.Origin, hidden) : ProjectCapabilities.IsOwned(card.Card.Origin, hidden);
        if (!allowed) { return false; }
        asked?.Invoke(this, new ProjectOpenRequestedEventArgs(card.Link));
        return true;
    }

    internal bool OpenLink(ProjectCardViewModel card)
    {
        if (ProjectSheetViewModel.FirstOpenable(card.Card.Links) is null) { return false; }
        _ = OpenLinkAsync(card, CancellationToken.None);
        return true;
    }

    internal async Task<bool> OpenLinkAsync(ProjectCardViewModel card, CancellationToken cancellationToken)
    {
        if (ProjectSheetViewModel.FirstOpenable(card.Card.Links) is not { } uri) { return false; }
        var opened = await LinkLaunch.Open(uri, cancellationToken).ConfigureAwait(true);
        if (opened) { Say(Labels.ProjectOpenedLink(card.Name)); }
        return opened;
    }

    private void Say(string text) => AnnouncementRequested?.Invoke(this, new ValueEventArgs<string>(text));

    private async Task OnRowStateSaved(string id, string said, CancellationToken cancellationToken)
    {
        var candidates = Neighbours(id);
        if (_url is { } url) { await Read(url, cancellationToken).ConfigureAwait(true); }
        Say(said);
        FocusRequested?.Invoke(this, FocusAfterStateSave(id, candidates));
    }

    private async Task OnRowHideDone(ProjectDoneEventArgs done, CancellationToken cancellationToken)
    {
        Say(done.Said);
        RowDone?.Invoke(this, done);
        await Settled(done, cancellationToken).ConfigureAwait(true);
    }

    private bool Viewed(ProjectView view)
    {
        SetView(view);
        return true;
    }

    private bool Asked(ProjectMenu menu)
    {
        MenuRequested?.Invoke(this, new ProjectMenuRequestedEventArgs(menu));
        return true;
    }

    // From no row J goes to the first and K to the last; at either end the selection stays. Focus follows the selection.
    private bool Move(int step)
    {
        var ids = Walk();
        if (ids.Count == 0)
        {
            return false;
        }

        var at = ids.FindIndex(id => string.Equals(id, SelectedId, StringComparison.Ordinal));
        var to = at >= 0 ? Math.Clamp(at + step, 0, ids.Count - 1) : (step > 0 ? 0 : ids.Count - 1);
        SelectedId = ids[to];
        MarkSelected();
        FocusRequested?.Invoke(this, new ProjectFocusEventArgs(ProjectFocus.Card, ids[to]));
        return true;
    }

    // Enter opens the selected row's sheet, the way a click does.
    private bool Opened()
    {
        if (SelectedCard is not { } card)
        {
            return false;
        }

        RequestOpen(card.Link);
        return true;
    }
}
