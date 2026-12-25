using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet's read and what it draws (<see cref="ProjectSheetViewModel"/>, continued).</summary>
internal sealed partial class ProjectSheetViewModel
{
    private CancellationTokenSource? _reads;

    private async Task Read(CancellationToken cancellationToken)
    {
        if (_url is not { } url || Id.Length == 0)
        {
            return;
        }

        if (_reads is { } older)
        {
            await older.CancelAsync().ConfigureAwait(true);
        }

        var mine = _reads = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var generation = ++_generation;
        try
        {
            await ReadOne(url, generation, mine.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return;   // a newer read, or another project, took over
        }
        finally
        {
            if (ReferenceEquals(_reads, mine))
            {
                _reads = null;
            }

            mine.Dispose();
        }
    }

    private async Task ReadOne(Uri url, int generation, CancellationToken cancellationToken)
    {
        var answer = await Api.Project(url, Id, cancellationToken).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;   // a newer read, or another project, took over
        }

        if (answer.IsSuccess)
        {
            Draw(answer.Value);
            await Task.WhenAll(
                ResolveItemChips(url, answer.Value.Project, generation, cancellationToken),
                ReviewSettings.Open(url, answer.Value.Project.Id, cancellationToken)).ConfigureAwait(true);
        }
        else
        {
            Failed(answer.Error);
        }
    }

    // The owner's own links: a led or attached card's first link is Linear's.
    private static IEnumerable<string> OwnerLinks(ProjectCardView card) =>
        card.Links.Skip(string.Equals(card.Origin, "handMade", StringComparison.Ordinal) ? 0 : 1).Select(l => l.Url);

    private void Draw(ProjectOne one)
    {
        var card = one.Project;
        // A pick not sent yet survives a refresh unless the saved state moved since the last draw.
        var keepPick = _one?.Project is { } drawn && string.Equals(drawn.Id, card.Id, StringComparison.Ordinal)
            && string.Equals(drawn.State, card.State, StringComparison.Ordinal);
        _one = one;
        // The name, the description and the lead are Linear's text for a Linear project: drawn plain, with escape sequences, control characters and bidirectional marks dropped.
        Heading = UntrustedText.Line(card.Name);
        OriginChip = Labels.ProjectOriginChip(card.Origin);
        StateText = Labels.ProjectStateWord(card.State) + (card.StateSetByOwner ? " · " + Labels.ProjectSetByYou : string.Empty);
        HealthWord = Labels.ProjectHealthWord(card.Health);
        HealthTone = HealthWord is null ? ChipTone.Neutral : card.Health switch
        {
            "onTrack" => ChipTone.Ok,
            "atRisk" => ChipTone.Attn,
            _ => ChipTone.Fail,
        };
        DrawFacts(card);
        Description = Plain(card.Description);
        Notes = Plain(card.Notes);
        Links = [.. card.Links.Select(Link)];
        Sources = ProjectSourceText.Chips(card.Branches, card.Items, _itemTitles);
        Repos = [.. card.Repos.Select(Repo)];
        if (!keepPick || SelectedState is null)
        {
            SelectedState = StateChoices.FirstOrDefault(s => string.Equals(s.Value, card.State, StringComparison.Ordinal));
        }
        DrawActions(card, one.Hidden);
        (ProblemText, Note) = (string.Empty, string.Empty);
        Phase = FramePhase.Shown;
        ApplyPendingAction();
    }

    private static string? Plain(string? text) => text is not null && UntrustedText.Block(text).Trim() is { Length: > 0 } plain ? plain : null;

    /// <summary>Re-words "Active 2h ago" from the clock now (the shell's one-second beat calls it).</summary>
    internal void Age()
    {
        if (_one?.Project.LastActivity is { } at)
        {
            ActivityText = Labels.ProjectActiveOn(_clock.GetUtcNow() - at);
        }
    }

    private void DrawFacts(ProjectCardView card)
    {
        LeadText = card.Lead is { } lead ? Labels.ProjectLead(lead.You, lead.Name is { } name ? UntrustedText.Line(name) : null) : null;
        TargetText = card.Target is { } target ? Labels.ProjectTarget(target) : null;
        IssuesText = card.Counting ? Labels.ProjectIssuesCounting : card.OpenIssues is { } issues ? Labels.ProjectOpenIssues(issues) : null;
        PrsText = card.OpenPrs is { } prs ? Labels.ProjectOpenPrs(prs) + (card.PrScope is { Length: > 0 } scope ? " " + scope : string.Empty) : null;
        ActivityText = card.LastActivity is { } at ? Labels.ProjectActiveOn(_clock.GetUtcNow() - at) : null;
        FinishedText = card.FinishedAt is { } finished ? Labels.ProjectFinishedOn(card.State, finished) : null;
    }

    // What the origin allows: a led card hides and takes typed sources and notes (#4509), an attached or hand-made one edits, sets its state and is removed, a hidden one only comes back.
    private void DrawActions(ProjectCardView card, bool hidden)
    {
        var owned = ProjectCapabilities.IsOwned(card.Origin, hidden);
        CanEdit = CanSetState = CanRemove = owned;
        CanEditName = ProjectCapabilities.CanEditName(card.Origin, hidden);
        CanClearState = owned && string.Equals(card.Origin, "attached", StringComparison.Ordinal) && card.StateSetByOwner;
        CanHide = EditsInLinear = ProjectCapabilities.CanHide(card.Origin, hidden);
        CanEditSources = ProjectCapabilities.CanEditNotes(card.Origin, hidden);
        CanCreateBoard = !hidden && !string.Equals(card.Origin, "handMade", StringComparison.Ordinal);
        CanUnhide = ProjectCapabilities.CanUnhide(hidden);
    }

    private ProjectLinkItem Link(ProjectLinkView link) => new(
        string.Equals(link.Label, "Linear", StringComparison.Ordinal) ? Labels.OpenIn("Linear") : UntrustedText.Line(link.Label),
        link.Url,
        MayOpen(link.Label, link.Url),
        Open);

    private ProjectLinkItem Repo(string repo) =>
        IsGitHubName(repo)
            ? new ProjectLinkItem(Labels.ProjectRepoPrs(repo), "https://github.com/" + repo + "/pulls", canOpen: true, Open)
            : new ProjectLinkItem(Labels.ProjectRepoNotSynced(repo), string.Empty, canOpen: false, Open);

    private Task<bool> Open(Uri uri, CancellationToken cancellationToken) => LinkLaunch.Open(uri, cancellationToken);

    // "owner/name", each part letters, digits, '.', '_' or '-'.
    private static bool IsGitHubName(string repo) =>
        repo.Split('/') is [{ Length: > 0 } owner, { Length: > 0 } name] && owner.Concat(name).All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    // Clickable only over https; a link labelled Linear or GitHub only on exactly that host.
    internal static bool MayOpen(string label, string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) || uri.UserInfo.Length > 0)
        {
            return false;
        }

        return label switch
        {
            "Linear" => string.Equals(uri.Host, "linear.app", StringComparison.OrdinalIgnoreCase),
            "GitHub" => string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase),
            _ => true,
        };
    }

    internal static Uri? FirstOpenable(IEnumerable<ProjectLinkView> links) =>
        links.Where(static l => MayOpen(l.Label, l.Url)).Select(static l => Uri.TryCreate(l.Url, UriKind.Absolute, out var u) ? u : null).FirstOrDefault(static u => u is not null);

    private void Failed(Error error)
    {
        if (IsShown && error.Kind == ErrorKind.NotFound)
        {
            // Removed elsewhere while the sheet was open: close it, never print the id or the code (#3719).
            Done?.Invoke(this, new ProjectDoneEventArgs(ProjectDone.Removed, Id, Labels.ProjectRemovedElsewhere, wentToFinished: false));
            return;
        }

        if (IsShown)
        {
            Note = Labels.ProjectSheetStale(error);
            return;
        }

        var unreadable = string.Equals(error.Code, SindriUiErrors.BadAnswer.Code, StringComparison.Ordinal);
        var unknown = !unreadable && error.Kind is ErrorKind.NotFound or ErrorKind.Invalid;
        _pendingAction = 0;
        ProblemText = unknown ? Labels.ProjectUnknown : unreadable ? Labels.ProjectsUnreadable : Labels.InstanceRefused(error);
        Phase = unknown ? FramePhase.NotFound : unreadable ? FramePhase.Unreadable : FramePhase.Refused;
    }

    private void Clear()
    {
        _one = null;
        _pendingAction = 0;
        (Heading, StateText, ProblemText, Note, SaveError, RemoveQuestion, Announcement) = (string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        SourcesNote = string.Empty;
        (OriginChip, HealthWord, LeadText, TargetText, IssuesText, PrsText, ActivityText, FinishedText, Description, Notes) = (null, null, null, null, null, null, null, null, null, null);
        (Links, Repos, Sources, SelectedState) = ([], [], [], null);
        (CanEdit, CanEditName, CanSetState, CanClearState, CanRemove, CanHide, CanUnhide) = (false, false, false, false, false, false, false);
        (CanEditSources, EditsInLinear, CanCreateBoard) = (false, false, false);
        (IsEditing, IsConflict, IsConfirmingRemove, IsConfirmingDiscard) = (false, false, false, false);
        ClearTarget();
        _itemTitles.Clear();
    }
}
