using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Links a card to a pull request, a branch or a web page.</summary>
internal sealed class LinkCardSheet : BoardSheet
{
    private const string PullRequest = "Pull request";
    private const string Branch = "Branch";
    private const string Page = "Web page";

    private readonly PhoneBoardCard _card;
    private readonly string? _repo;

    internal LinkCardSheet(PhoneBoardCard card, string? repo, BoardSheetPorts ports)
        : base("Link card", ports)
    {
        (_card, _repo) = (card, repo);
        Kind = new PickOne("Link to", [PullRequest, Branch, Page], PullRequest);
        Kind.PropertyChanged += (_, _) => OnChanged(nameof(Hint));
        Link = new PhoneCommand(() => Busy(Send));
    }

    public string Heading => _card.Title;

    public PickOne Kind { get; }

    public string Reference
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(CanLink));
        }
    } = string.Empty;

    public string Hint => Kind.Value switch
    {
        PullRequest => "owner/name#42 or its GitHub link",
        Branch => "owner/name:branch",
        _ => "https://…",
    };

    public bool CanLink => !string.IsNullOrWhiteSpace(Reference);

    public PhoneCommand Link { get; }

    internal override bool IsDirty => CanLink;

    /// <summary>Reads what was typed.</summary>
    /// <param name="kind">What it is to be.</param>
    /// <param name="typed">The text.</param>
    /// <param name="repo">The board's repo, for a number or a branch alone.</param>
    /// <returns>The kind and the reference as Sindri takes them, or null.</returns>
    internal static (string Kind, string Reference)? Read(string kind, string typed, string? repo) => kind switch
    {
        PullRequest => PullOf(typed, repo) is { } pull ? ("pr", pull) : null,
        Branch => BranchOf(typed, repo) is { } branch ? ("branch", branch) : null,
        _ => BoardText.HttpsLink(typed) is { } page ? ("evidence", page.AbsoluteUri) : null,
    };

    private static string? PullOf(string typed, string? repo)
    {
        if (BoardText.HttpsLink(typed) is { } link && string.Equals(link.Host, "github.com", StringComparison.Ordinal))
        {
            return link.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries) is [var owner, var name, "pull", var number, ..]
                ? Known($"{owner}/{name}#{number}")
                : null;
        }

        return Known(typed) ?? (repo is null ? null : Known($"{repo}#{typed.TrimStart('#')}"));
    }

    private static string? Known(string reference) => CardPull.Read(reference) is null || BoardText.GitHubLink(reference, "pull") is null ? null : reference;

    private static string? BranchOf(string typed, string? repo)
    {
        var whole = typed.Contains(':', StringComparison.Ordinal) ? typed : repo is null ? string.Empty : $"{repo}:{typed}";
        return whole.Split(':') is [var at, { Length: > 0 } branch]
            && at.Split('/') is [{ Length: > 0 }, { Length: > 0 }] && !branch.Any(char.IsWhiteSpace)
            ? whole : null;
    }

    private async Task Send()
    {
        if (Read(Kind.Value, BoardText.Clean(Reference).Trim(), _repo) is not { } link)
        {
            Problem = $"Write it as {Hint}.";
            return;
        }

        // why: the version is the one the card has now, which a refusal's read of the board brings up to date
        var body = new LinkBoardCardBody(
            _card.Id, link.Kind, link.Reference, Primary: string.Equals(link.Kind, "pr", StringComparison.Ordinal), _card.Facts.Stored?.Version);
        if (await Send(() => Api.LinkBoardCard(Address, body, CancellationToken.None)).ConfigureAwait(true) is not null)
        {
            Reference = string.Empty;
            Leave();
        }
    }
}
