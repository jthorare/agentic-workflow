using System.Text.RegularExpressions;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The "Branch" box of the Card Detail Panel (<see cref="BoardHubViewModel"/>, continued): a typed branch, repository-qualified reference, or GitHub branch address links the card to it (issue 6830).</summary>
internal sealed partial class BoardHubViewModel
{
    private const int MaxBranchLength = 200;
    private const int MaxBranchRefLength = 300;   // matches BoardCardTarget.MaxRef

    private static readonly string[] _branchUrlPrefixes = ["http://", "https://", "github.com/", "www.github.com/"];
    private static readonly string[] _forbiddenBranchTokens = ["..", "@{", "//", "/."];

    private string _refusedBranch = string.Empty;   // the branch that the note says a send didn't link; empty for any other note

    /// <summary>What is typed or pasted. A change takes the note away.</summary>
    public string BranchDraft
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                Set(ref field, value);
                BranchNote = string.Empty;
                Changed(nameof(CanLinkBranch));
            }
        }
    } = string.Empty;

    /// <summary>What came of the last link: why it didn't happen, or that it did.</summary>
    public string BranchNote { get; private set { Set(ref field, value); Changed(nameof(HasBranchNote)); } } = string.Empty;

    /// <summary>True when the note says why nothing was linked, which is drawn in red.</summary>
    public bool IsBranchRefused { get; private set => Set(ref field, value); }

    /// <summary>True when there is a note to show.</summary>
    public bool HasBranchNote => BranchNote.Length > 0;

    /// <summary>True for a stored card with no branch linked yet.</summary>
    public bool ShowLinkBranch => IsStoredCard && SelectedCard is { HasLinkedBranch: false };

    /// <summary>True while the selected card's branch link is on its way.</summary>
    public bool IsSendingBranch => SelectedCard is { } card && _linking.Contains((card.Id, "branch"));

    /// <summary>True when there is something to link.</summary>
    public bool CanLinkBranch => !IsSendingBranch && !string.IsNullOrWhiteSpace(BranchDraft);

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The box's heading.</summary>
    public string DetailBranchTitle => Labels.BoardDetailBranchSection;

    /// <summary>The field's accessible name.</summary>
    public string DetailBranchName => Labels.BoardDetailBranchName;

    /// <summary>The field's placeholder.</summary>
    public string DetailBranchPrompt => Labels.BoardDetailBranchPrompt;

    /// <summary>The button.</summary>
    public string DetailBranchLinkText => Labels.BoardDetailBranchLink;
#pragma warning restore CA1822, MA0041

    private static Regex BranchReference { get; } = new($@"^{PrRepo}:(?<branch>.+)\z", PrOptions, Regex.InfiniteMatchTimeout);

    private static Regex BranchAddress { get; } = new($@"^((?i:https?)://)?(?i:(www\.)?github\.com)/{PrRepo}/tree/(?<branch>[^?#]+)([?#].*)?\z", PrOptions, Regex.InfiniteMatchTimeout);

    /// <summary>Links the selected card to the typed branch and reads the board and card links again.</summary>
    internal async Task LinkBranch(CancellationToken cancellationToken)
    {
        if (!CanLinkBranch || !ShowLinkBranch || SelectedCard is not { } card)
        {
            return;
        }

        var (reference, unread) = ReadBranch(BoardText.Clean(BranchDraft));
        if (reference is null)
        {
            SayAboutBranch(unread, refused: true);
            return;
        }

        var link = new LinkBoardCardBody(card.Id, "branch", reference, Primary: false, Version: card.Version > 0 ? card.Version : null);
        var row = new LinkRowCallbacks(
            () => Changed(nameof(IsSendingBranch), nameof(CanLinkBranch)),
            note => SayAboutBranch(note, refused: true, sent: reference),
            ShowBranchLinked,
            ShowsBranch,
            () => ShowLinkBranch,
            ReloadCard: true);
        await SendLink(link, row, cancellationToken).ConfigureAwait(true);
    }

    // the note is seen until a read draws the linked branch and the row goes; it stays when that read fails
    private void ShowBranchLinked()
    {
        ClearBranchDraft();
        if (ShowLinkBranch)
        {
            SayAboutBranch(Labels.BoardDetailBranchLinked, refused: false);
        }
    }

    // a read that draws a linked branch empties the row, so nothing old stands there when the link is removed later;
    // a refusal in the row moves to the card first, or a newer read would take it away unread
    private void RefreshLinkBranch()
    {
        if (ShowLinkBranch)
        {
            Changed(nameof(ShowLinkBranch));
        }
        else
        {
            if (HasBranchNote && _refusedBranch.Length > 0 && SelectedCard is { } card && !ShowsBranch(card, _refusedBranch))
            {
                card.ShowProblem(BranchNote);
            }

            ClearBranchDraft();
        }
    }

    private void SyncLinkedBranch(BoardCardViewModel card)
    {
        if (Seat is { } detail)
        {
            card.LinkedBranch = LinkedBranchOf(detail);
            RefreshLinkBranch();
        }
    }

    private static string LinkedBranchOf(CardReplyDetailView detail) =>
        detail.Links?.FirstOrDefault(static l => string.Equals(l.Kind, "branch", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(l.Reference))?.Reference ?? string.Empty;

    // repo name comparison is case-insensitive, while git branch names remain case-sensitive
    private static bool ShowsBranch(BoardCardViewModel card, string reference) =>
        card.LinkedBranch.Split(':', 2) is [var shownRepo, var shownBranch]
        && reference.Split(':', 2) is [var wantedRepo, var wantedBranch]
        && string.Equals(shownRepo, wantedRepo, StringComparison.OrdinalIgnoreCase)
        && string.Equals(shownBranch, wantedBranch, StringComparison.Ordinal);

    private void SayAboutBranch(string note, bool refused, string sent = "") => (_refusedBranch, IsBranchRefused, BranchNote) = (sent, refused, note);

    private void ClearBranchDraft()
    {
        (_refusedBranch, BranchDraft, BranchNote) = (string.Empty, string.Empty, string.Empty);
        Changed(nameof(ShowLinkBranch), nameof(IsSendingBranch), nameof(CanLinkBranch));
    }

    // 'owner/name:branch', or null and the sentence that says why the text can't be read
    private (string? Reference, string Unread) ReadBranch(string typed)
    {
        if (BranchAddress.Match(typed) is { Success: true } address)
        {
            return FormatBranch(address.Groups["repo"].Value, address.Groups["branch"].Value.TrimEnd('/'));
        }

        if (_branchUrlPrefixes.Any(prefix => typed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            return (null, Labels.BoardDetailBranchUnread);
        }

        if (typed.Contains(':', StringComparison.Ordinal))
        {
            return BranchReference.Match(typed) is { Success: true } explicitRef
                ? FormatBranch(explicitRef.Groups["repo"].Value, explicitRef.Groups["branch"].Value)
                : (null, Labels.BoardDetailBranchUnread);
        }

        if (!IsValidBranchName(typed))
        {
            return (null, Labels.BoardDetailBranchUnread);
        }

        return string.IsNullOrEmpty(Repo) ? (null, Labels.BoardDetailBranchNoRepo) : FormatBranch(Repo, typed);
    }

    private static (string? Reference, string Unread) FormatBranch(string repo, string branch)
    {
        if (!IsValidBranchName(branch) || repo.Length + 1 + branch.Length > MaxBranchRefLength)
        {
            return (null, Labels.BoardDetailBranchUnread);
        }

        return ($"{repo}:{branch}", string.Empty);
    }

    private static bool IsValidBranchName(string branch) =>
        branch.Length is > 0 and <= MaxBranchLength
        && !string.Equals(branch, "@", StringComparison.Ordinal)
        && branch[0] is not ('-' or '/' or '.')
        && branch[^1] is not ('/' or '.')
        && !branch.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)
        && !branch.StartsWith("refs/", StringComparison.OrdinalIgnoreCase)
        && !branch.Contains(".lock/", StringComparison.OrdinalIgnoreCase)
        && !_forbiddenBranchTokens.Any(t => branch.Contains(t, StringComparison.Ordinal))
        && !branch.Any(IsForbiddenBranchChar);

    private static bool IsForbiddenBranchChar(char c) =>
        char.IsControl(c) || char.IsWhiteSpace(c) || c is '~' or '^' or ':' or '?' or '*' or '[' or '\\';
}
