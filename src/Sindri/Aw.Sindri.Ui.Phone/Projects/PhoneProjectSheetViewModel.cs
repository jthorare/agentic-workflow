using System.Globalization;
using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>
/// One project and what can be done with it. It is the same object for as long as the tab lives, so notes that are being typed survive a new read, a fold and a
/// link that drops.
/// </summary>
internal sealed partial class PhoneProjectSheetViewModel : ObservableObject, IListed
{
    private readonly PhoneTabContext _context;
    private readonly Func<string?, Task> _read;
    private ProjectCardView _card;
    private string _drawnPrs = string.Empty;
    private string _drawnLinks = string.Empty;

    /// <summary>A project.</summary>
    /// <param name="context">The computer, and the ways to the other tabs.</param>
    /// <param name="card">The project as served.</param>
    /// <param name="open">Opens it from the list.</param>
    /// <param name="read">Reads the list again, and says over it what was done.</param>
    internal PhoneProjectSheetViewModel(PhoneTabContext context, ProjectCardView card, PhoneCommand open, Func<string?, Task> read)
    {
        (_context, _card, _read) = (context, card, read);
        Row = new PhoneProjectRow(card.Id, open);
        EditNotes = new PhoneCommand(Edit);
        SaveNotes = new PhoneCommand(Save);
        CancelNotes = new PhoneCommand(() => Leave(static () => { }));
        Discard = new PhoneCommand(Drop);
        KeepEditing = new PhoneCommand(() => IsAskingDiscard = false);
        Hide = new PhoneCommand(ChangeHidden);
        AskRemove = new PhoneCommand(() => (Problem, IsAskingRemove) = (null, true));
        KeepProject = new PhoneCommand(() => IsAskingRemove = false);
        Remove = new PhoneCommand(Detach);
        CreateBoard = new PhoneCommand(MakeBoard);
        StartAgent = new PhoneCommand(() => _context.OpenStartAgent(StartRepo, $"Work on the project {Title}."));
        AskMate = new PhoneCommand(() => _context.OpenMateWithPrompt(new($"About the project {Title}: ")));
    }

    public string Id => _card.Id;

    public string Title => Row.Title;

    public string Summary => Row.Summary;

    /// <summary>Gets its row in the list. The page says the same words first.</summary>
    public PhoneProjectRow Row { get; }

    /// <summary>Gets the lead, the target and the counts, one line each.</summary>
    public IReadOnlyList<string> Facts { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets why Sindri says it is on or off track, or null.</summary>
    public string? HealthReason { get; private set => Set(ref field, value); }

    public IReadOnlyList<PhoneProjectPrs> Prs { get; private set => Set(ref field, value); } = [];

    public IReadOnlyList<PhoneProjectLink> Links { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets the repos, one per line, or null.</summary>
    public string? Repos { get; private set => Set(ref field, value); }

    /// <summary>Gets the typed branches and work items, one per line, or null.</summary>
    public string? Sources { get; private set => Set(ref field, value); }

    /// <summary>Gets why a link didn't open.</summary>
    public LinkNote Link { get; } = new();

    public PhoneCommand StartAgent { get; }

    public PhoneCommand AskMate { get; }

    // why: a start names a repo as Sindri's profile does, without its owner
    private string? StartRepo => RepoNames(_card).FirstOrDefault() is { } repo ? repo[(repo.LastIndexOf('/') + 1)..] : null;

    internal void Show(ProjectCardView card, bool hidden, DateTimeOffset now)
    {
        (_card, IsHidden) = (card, hidden);
        Row.Show(card, now);
        var facts = FactsOf(card, now).ToList();
        Facts = facts.SequenceEqual(Facts, StringComparer.Ordinal) ? Facts : facts;
        HealthReason = card.Truth?.Health?.Reason is { Length: > 0 } why ? UntrustedText.Line(why) : null;
        Repos = Lines(RepoNames(card));
        Sources = Lines([.. (card.Branches ?? []).Select(static b => $"{b.Repo}:{b.Name}{(b.Prefix ? "*" : string.Empty)}"), .. card.Items ?? []]);
        ShowPrs(card);
        ShowLinks(card);
        ShowNotes(card);
        foreach (var name in (string[])[nameof(Title), nameof(Summary), nameof(CanHide), nameof(HideLabel), nameof(CanRemove), nameof(CanCreateBoard)])
        {
            OnChanged(name);
        }
    }

    private static string? Lines(List<string> lines) => lines.Count == 0 ? null : string.Join('\n', lines.Select(UntrustedText.Line));

    private static List<string> RepoNames(ProjectCardView card) =>
        [.. card.Repos.Concat((card.Truth?.OpenPrs ?? []).Select(static p => p.Repo)).Distinct(StringComparer.Ordinal)];

    private static IEnumerable<string> FactsOf(ProjectCardView card, DateTimeOffset now)
    {
        yield return LeadOf(card.Lead);
        var (target, _) = ProjectRows.Target(card.Target, DateOnly.FromDateTime(now.DateTime));
        yield return target.Length > 0 ? "Target: " + target : "No target date";
        if (card.Counting)
        {
            yield return Labels.ProjectIssuesCounting;
        }
        else if (card.OpenIssues is { } issues)
        {
            yield return Labels.ProjectOpenIssues(issues) + " in Linear";
        }

        if (card.Truth is { RunningAgents: > 0 } truth)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"{truth.RunningAgents} {(truth.RunningAgents == 1 ? "agent" : "agents")} running");
        }

        if (!card.Synced)
        {
            yield return "No longer synced from Linear";
        }
    }

    private static string LeadOf(ProjectLeadView? lead) => lead is null
        ? "No lead"
        : Labels.ProjectLead(lead.You, lead.Name is { } name ? UntrustedText.Line(name) : null);

    // why: new rows are new buttons, and one that is replaced between a finger's press and its lift loses the tap
    private void ShowPrs(ProjectCardView card)
    {
        var open = card.Truth?.OpenPrs ?? [];
        var now = string.Join('\n', open);
        if (!string.Equals(now, _drawnPrs, StringComparison.Ordinal))
        {
            _drawnPrs = now;
            var known = ProjectRows.PrStateOrder;
            Prs = [.. open.GroupBy(static p => p.State, StringComparer.Ordinal)
                .OrderBy(g => Place(known, g.Key))
                .Select(g => new PhoneProjectPrs(Labels.ProjectPrStateHeading(g.Key), [.. g.Select(Pr)]))];
        }
    }

    private static int Place(IReadOnlyList<string> known, string state)
    {
        for (var i = 0; i < known.Count; i++)
        {
            if (string.Equals(known[i], state, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return known.Count;
    }

    private PhoneProjectPr Pr(ProjectTruthPrView pr)
    {
        var who = pr.WaitsOnYou == true ? " · waits on you"
            : pr.WaitingOn is { Length: > 0 } names ? " · waits on " + UntrustedText.Line(names) : string.Empty;
        return new(
            UntrustedText.Line(pr.Title),
            string.Create(CultureInfo.InvariantCulture, $"{pr.Repo}#{pr.Number}{who}"),
            new PhoneCommand(() => _context.OpenReview(pr.Repo, pr.Number)));
    }

    private static PhoneProjectLink? LinkOf(ProjectLinkView link) =>
        BoardText.HttpsLink(link.Url) is { } at ? new PhoneProjectLink(UntrustedText.Line(link.Label), at) : null;

    private void ShowLinks(ProjectCardView card)
    {
        var now = string.Join('\n', card.Links);
        if (!string.Equals(now, _drawnLinks, StringComparison.Ordinal))
        {
            _drawnLinks = now;
            Links = [.. card.Links.Select(LinkOf).OfType<PhoneProjectLink>()];
        }
    }
}
