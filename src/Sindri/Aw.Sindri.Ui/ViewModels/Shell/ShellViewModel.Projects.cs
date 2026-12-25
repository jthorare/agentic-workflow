using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Palette;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The Projects page in the shell (<see cref="ShellViewModel"/>, continued; Projects page spec §7): the tab after Home. It reads while it is the page shown.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Projects page's list.</summary>
    public ProjectsPageViewModel Projects { get; private set; }

    /// <summary>The project card's sheet.</summary>
    public ProjectSheetViewModel ProjectSheet { get; private set; }

    /// <summary>The Add project sheet.</summary>
    public ProjectAddViewModel ProjectAdd { get; private set; }

    /// <summary>True when the sheet is the Add project sheet.</summary>
    public bool IsProjectAddSheet => SheetLink?.Kind == DeepLinkKind.ProjectAdd;

    /// <summary>The session reference is an identifier during loading. The resolved session name uses the UI face.</summary>
    public bool SheetTitleIsMono => IsSessionSheet
        ? string.Equals(SheetTitle, AgentSheet.Ref, StringComparison.Ordinal)
        : !IsProjectSheet && !IsProjectAddSheet && !IsPinSheet && !IsLibrarySheet && !IsFixTaskSheet;

    /// <summary>True when the sheet's subject is a project.</summary>
    public bool IsProjectSheet => SheetLink?.Kind == DeepLinkKind.Project;

    /// <summary>The project whose card opened the sheet (its id), where Esc returns focus; null when it was opened some other way.</summary>
    internal string? OpenerProject { get; private set; }

    /// <summary>True when the Add project button opened the sheet, so Esc returns focus to it.</summary>
    internal bool OpenerAdd { get; private set; }

    /// <summary>True on Projects.</summary>
    public bool IsProjects => CurrentPage == PageId.Projects;

    // The Projects page's own keys (1 to 4, O, B, J / K, Enter, row keys; C adds a project on Projects, #2964).
    private bool ProjectsKeyPressed(string key, bool inSheet)
    {
        if (IsProjects && string.Equals(key, "C", StringComparison.Ordinal) && !IsProjectAddSheet) { Projects.RequestAdd(); return true; }
        return !inSheet && IsProjects && Projects.Press(key);
    }

    [MemberNotNull(nameof(Projects), nameof(ProjectSheet), nameof(ProjectAdd))]
    private void InitProjects(ILauncher launcher)
    {
        Projects = new ProjectsPageViewModel(_api, _clock, launcher);
        ProjectSheet = new ProjectSheetViewModel(_api, launcher, _clock);
        ProjectAdd = new ProjectAddViewModel(_api, Health.ApiUrl);
        Health.Follow(Projects.Refresh);
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsProjects), StringComparison.Ordinal))
            {
                Projects.SetShown(IsProjects);
            }
        };
        Health.Follow((url, token) => IsProjectSheet && IsSheetOpen ? ProjectSheet.Refresh(url, token) : Task.CompletedTask);
        Projects.OpenRequested += (_, e) =>
        {
            OpenSheet(e.Link);
            OpenerProject = Uri.UnescapeDataString(e.Link.Subject ?? string.Empty);   // Esc comes back to this card, after the sheet's own opening cleared it
        };
        Projects.EditNotesRequested += (_, e) => OpenProjectForAction(e.Link, remove: false);
        Projects.RemoveRequested += (_, e) => OpenProjectForAction(e.Link, remove: true);
        Projects.AnnouncementRequested += (_, e) => _line.Say(e.Value);
        ProjectSheet.Done += OnProjectDone;
        ProjectSheet.BoardCreated += OnProjectBoardCreated;
        ProjectSheet.IssuesRequested += (_, e) => OpenProjectIssues(e.ProjectId, e.ProjectName);
        ProjectSheet.PrRequested += (_, e) => OpenReviewPage(e.Repo, e.Number);
        Projects.Laid += OnProjectsLaid;
        WireProjectAdd();
        ProjectSheet.PropertyChanged += OnProjectSheetChanged;
    }

    private void OpenProjectForAction(DeepLink link, bool remove)
    {
        OpenSheet(link);
        OpenerProject = Uri.UnescapeDataString(link.Subject ?? string.Empty);
        if (remove) { ProjectSheet.RequestRemoveOnShow(); } else { ProjectSheet.RequestEditNotesOnShow(); }
    }

    private IReadOnlyList<PaletteEntry> ProjectPaletteEntries()
    {
        var entries = new List<PaletteEntry>();
        var target = IsProjectSheet && IsSheetOpen ? Projects.CardOf(ProjectSheet.Id) : IsProjects ? Projects.SelectedCard : null;
        if (target is not null) { AddTargetProjectEntries(entries, target); }
        foreach (var card in Projects.VisibleProjects())
        {
            entries.Add(PaletteEntry.ForAction("project:open:" + card.Id, Labels.PaletteOpenProject(card.Name), string.Empty, () => Navigate(card.Link)));
        }

        return entries;
    }

    private void AddTargetProjectEntries(List<PaletteEntry> entries, ProjectCardViewModel card)
    {
        var hidden = Projects.IsHiddenCard(card.Id);
        var led = string.Equals(card.Card.Origin, "led", StringComparison.Ordinal);
        if (!hidden && !led)
        {
            entries.Add(PaletteEntry.ForAction("project:state", Labels.PaletteProjectAction(Labels.ProjectSetState, card.Name), "S", () => Projects.RowAction.OpenState(card.Card, hidden: false)));
            entries.Add(PaletteEntry.ForAction("project:remove", Labels.PaletteProjectAction(Labels.ProjectRemove, card.Name), "Delete", () => OpenProjectForAction(card.Link, remove: true)));
        }

        if (led || hidden) { entries.Add(PaletteEntry.ForAction("project:hide", Labels.PaletteProjectAction(hidden ? Labels.ProjectUnhide : Labels.ProjectHide, card.Name), "H", () => _ = Projects.RowAction.OpenHideConfirm(card.Card, hidden))); }
        if (!hidden) { entries.Add(PaletteEntry.ForAction("project:notes", Labels.PaletteProjectAction(Labels.ProjectNotesEdit, card.Name), "E", () => OpenProjectForAction(card.Link, remove: false))); }
        AddTargetProjectLink(entries, card);
    }

    private void AddTargetProjectLink(List<PaletteEntry> entries, ProjectCardViewModel card)
    {
        if (card.Card.Links.FirstOrDefault(static l => ProjectSheetViewModel.MayOpen(l.Label, l.Url)) is { } link)
        {
            var verb = string.Equals(link.Label, "Linear", StringComparison.Ordinal) ? Labels.PaletteOpenInLinear : Labels.PaletteOpenLink;
            entries.Add(PaletteEntry.ForAction("project:link", Labels.PaletteProjectAction(verb, card.Name), "Shift+O", () => _ = Projects.OpenLink(card)));
        }
    }

    private void OnProjectsLaid(object? sender, EventArgs e)
    {
        if (IsProjectSheet && SheetLink?.Subject is { } subject)
        {
            ProjectSheet.EditNotesWith(Projects.CardOf(Uri.UnescapeDataString(subject)));   // a sheet opened before the page read gets its row now
        }
    }

    private void OnProjectSheetChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(ProjectSheetViewModel.Heading), StringComparison.Ordinal))
        {
            Changed(nameof(SheetTitle), nameof(SheetName), nameof(EdgeTabName), nameof(EdgeTabText));
        }
        else if (string.Equals(e.PropertyName, nameof(ProjectSheetViewModel.Announcement), StringComparison.Ordinal) && ProjectSheet.Announcement.Length > 0)
        {
            _line.Say(ProjectSheet.Announcement);
        }
    }

    // The Add project sheet: the page's button opens it, Cancel closes it, and an added project closes it with the sentence said.
    private void WireProjectAdd()
    {
        Projects.ConnectRequested += (_, _) => GoTo(PageId.Connections);
        ProjectAdd.ConnectRequested += (_, _) => GoTo(PageId.Connections);
        Projects.AddRequested += (_, _) =>
        {
            ProjectAdd.SetLinearConnected(!Projects.IsLinearMissing);
            OpenSheet(DeepLink.ProjectAdd);
            OpenerAdd = true;   // Esc comes back to the button, after the sheet's own opening cleared it
        };
        ProjectAdd.Cancelled += (_, _) => CloseSheet();
        ProjectAdd.Added += (sender, e) =>
        {
            OnProjectDone(sender, e);
            _line.Say(e.Said);
        };
    }

    // The project part of opening the sheet (OnSheetOpened): the sheet names its project at once and reads it.
    private void OnProjectSheetOpened(DeepLink link)
    {
        (OpenerProject, OpenerAdd) = (null, false);
        Changed(nameof(IsProjectSheet), nameof(IsProjectAddSheet), nameof(SheetTitleIsMono));
        if (link.Kind == DeepLinkKind.ProjectAdd)
        {
            ProjectAdd.Reset();
            return;
        }

        if (link.Kind != DeepLinkKind.Project || link.Subject is not { } subject)
        {
            return;
        }

        ProjectSheet.Show(subject);
        ProjectSheet.EditNotesWith(Projects.CardOf(Uri.UnescapeDataString(subject)));   // the rows have no notes area: the sheet edits the notes through the project's row
        if (Health.ApiUrl() is { } url)
        {
            _ = ProjectSheet.Open(url, subject, CancellationToken.None);
        }
    }

    // The project part of reopening the sheet (ReopenSheet): the card may have changed while the sheet was closed.
    private void OnProjectSheetReopened()
    {
        if (IsProjectSheet && Health.ApiUrl() is { } url)
        {
            _ = ProjectSheet.Refresh(url, CancellationToken.None);
        }
    }

    // A write took the card off the page (or back): the sheet closes without an edge tab, since its card is gone, and the page reads again and moves focus.
    private void OnProjectDone(object? sender, ProjectDoneEventArgs e)
    {
        CloseSheet();
        SheetLink = null;
        Changed(nameof(SheetLink), nameof(SheetSubject), nameof(HasEdgeTab), nameof(IsEdgeTabShown), nameof(IsProjectSheet), nameof(IsProjectAddSheet), nameof(SheetTitleIsMono), nameof(SheetTitle), nameof(SheetName), nameof(EdgeTabName), nameof(EdgeTabText));
        _ = Projects.Settled(e, CancellationToken.None);
    }

    private void OpenProjectIssues(string projectId, string projectName)
    {
        if (IsSheetOpen)
        {
            CloseSheet();
        }

        Linear.FilterByProject(projectId, projectName);
        OpenLinear();
    }

    // Creating a project-backed board closes the sheet and navigates straight to Work -> Board on the new board.
    private void OnProjectBoardCreated(object? sender, ProjectBoardCreatedEventArgs e)
    {
        CloseSheet();
        SheetLink = null;
        Changed(nameof(SheetLink), nameof(SheetSubject), nameof(HasEdgeTab), nameof(IsEdgeTabShown), nameof(IsProjectSheet), nameof(IsProjectAddSheet), nameof(SheetTitleIsMono), nameof(SheetTitle), nameof(SheetName), nameof(EdgeTabName), nameof(EdgeTabText));
        if (OpenBoard() && e.BoardId.Length > 0)
        {
            _ = Board.OpenCreatedBoard(e.BoardId, CancellationToken.None);
        }
    }
}
