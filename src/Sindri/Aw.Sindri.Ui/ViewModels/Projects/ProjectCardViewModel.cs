using System.Globalization;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Projects;
using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>One project's card on the Projects page (mockup B). Kept by id across reads and updated in place; it maps served fields to words and decides nothing.</summary>
internal sealed partial class ProjectCardViewModel : ObservableObject
{
    private readonly TimeProvider _clock;
    private readonly ISindriApi? _api;
    private readonly Func<Uri?>? _apiUrl;

    internal ProjectCardViewModel(ProjectCardView card, TimeProvider clock, ISindriApi? api = null, Func<Uri?>? apiUrl = null)
    {
        (Card, _clock, _api, _apiUrl) = (card, clock, api, apiUrl);
        Derive();
    }

    /// <summary>The project as last served.</summary>
    internal ProjectCardView Card { get; private set; }

    /// <summary>The project's id.</summary>
    public string Id => Card.Id;

    /// <summary>The link that opens this card's sheet: the id escaped as one segment, since a led project's key holds a slash.</summary>
    internal DeepLink Link => new(DeepLinkKind.Project, Uri.EscapeDataString(Card.Id));

    /// <summary>The version a write sends.</summary>
    public long Version => Card.Version;

    /// <summary>The name, drawn plain: a Linear project's name is Linear's text. Sorting and search read <see cref="Card"/>'s.</summary>
    public string Name => UntrustedText.Line(Card.Name);

    /// <summary>"attached", "by hand", or null for a led project.</summary>
    public string? OriginChip { get; private set => Set(ref field, value); }

    /// <summary>"on track", "at risk", "off track", or null.</summary>
    public string? HealthWord { get; private set => Set(ref field, value); }

    /// <summary>The health dot's tone: Ok, Attn or Fail; Neutral when there is no health.</summary>
    public ChipTone HealthTone { get; private set => Set(ref field, value); } = ChipTone.Neutral;

    /// <summary>The state in words.</summary>
    public string StateWord { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The open issue count, "…" while counting, null when unknown.</summary>
    public string? IssuesValue { get; private set => Set(ref field, value); }

    /// <summary>"open issues", or "counting"; null with no count.</summary>
    public string? IssuesLabel { get; private set => Set(ref field, value); }

    /// <summary>The open PR count, or null.</summary>
    public string? PrsValue { get; private set => Set(ref field, value); }

    /// <summary>True when there is an issue count or a PR count to show: a card with neither draws no counts row.</summary>
    public bool HasCounts => IssuesValue is not null || PrsValue is not null;

    /// <summary>"open PRs", the label under the PR count.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string PrsLabel => Labels.ProjectPrsLabel;
#pragma warning restore CA1822, MA0041

    /// <summary>The first line of the note, cut to 80 characters; null without a note.</summary>
    public string? NotesFace { get; private set => Set(ref field, value); }

    /// <summary>The footer's parts, in order.</summary>
    public IReadOnlyList<string> Footer { get; private set => Set(ref field, value); } = [];

    /// <summary>The footer's parts joined with " · ".</summary>
    public string FooterText => string.Join(" · ", Footer);

    /// <summary>True when the project is no longer synced.</summary>
    public bool IsGone { get; private set => Set(ref field, value); }

    /// <summary>What a gone card says.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string GoneText => Labels.ProjectGone;
#pragma warning restore CA1822, MA0041

    /// <summary>True while the card shows its name and origin chip only (Context is down).</summary>
    public bool NamesOnly { get; internal set => Set(ref field, value); }

    /// <summary>The card's accessible name.</summary>
    public string AccessibleName { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Re-words the card's and row's activity ages from the clock now (the shell's one-second beat calls it).</summary>
    internal void Age()
    {
        if (Card.LastActivity is not { } activity)
        {
            return;
        }

        var footer = Parts();
        if (!footer.SequenceEqual(Footer, StringComparer.Ordinal))
        {
            Footer = footer;
            OnChanged(nameof(FooterText));
        }

        AgeRow(activity);
    }

    /// <summary>Takes a newer serving of the same project and redraws only what changed.</summary>
    /// <param name="card">The card as served now.</param>
    internal void Update(ProjectCardView card)
    {
        if (Same(Card, card))
        {
            return;   // the same project as before: nothing to redraw
        }

        Card = card;
        Derive();
    }

    // Records compare their list members by reference, so a new serving of the same project is never equal; compare the lists by their items.
    private static bool Same(ProjectCardView kept, ProjectCardView served) =>
        kept == (served with { Repos = kept.Repos, Links = kept.Links, Truth = kept.Truth, Branches = kept.Branches, Items = kept.Items })
        && kept.Repos.SequenceEqual(served.Repos, StringComparer.Ordinal)
        && kept.Links.SequenceEqual(served.Links)
        && (kept.Branches ?? []).SequenceEqual(served.Branches ?? [])
        && (kept.Items ?? []).SequenceEqual(served.Items ?? [], StringComparer.Ordinal)
        && SameTruth(kept.Truth, served.Truth);

    private static bool SameTruth(ProjectTruthView? kept, ProjectTruthView? served) =>
        kept is null || served is null
            ? kept == served
            : kept == (served with { OpenPrs = kept.OpenPrs }) && kept.OpenPrs.SequenceEqual(served.OpenPrs);

    // A finished project (done or canceled) has no health: the word and the dot mean nothing once it is over.
    private bool IsFinished => string.Equals(Card.State, "done", StringComparison.Ordinal) || string.Equals(Card.State, "canceled", StringComparison.Ordinal) || string.Equals(Card.State, "cancelled", StringComparison.Ordinal);

    private void Derive()
    {
        OnChanged(nameof(Name));
        OnChanged(nameof(Version));
        OnChanged(nameof(EditName));
        OnChanged(nameof(SaveName));
        OnChanged(nameof(CancelName));
        OnChanged(nameof(ReloadName));
        OriginChip = Labels.ProjectOriginChip(Card.Origin);
        HealthWord = IsFinished ? null : Labels.ProjectHealthWord(Card.Health);
        HealthTone = HealthWord is null ? ChipTone.Neutral : Card.Health switch
        {
            "onTrack" => ChipTone.Ok,
            "atRisk" => ChipTone.Attn,
            _ => ChipTone.Fail,
        };
        StateWord = Labels.ProjectStateWord(Card.State);
        (IssuesValue, IssuesLabel) = Card.Counting
            ? ("…", "counting")
            : Card.OpenIssues is { } issues ? (issues.ToString(CultureInfo.InvariantCulture), "open issues") : (null, null);
        // why: a project none of whose issues reach a PR has no repos, and mockup B shows no PR count for it rather than a 0
        PrsValue = Card.Repos.Count > 0 ? Card.OpenPrs?.ToString(CultureInfo.InvariantCulture) : null;
        OnChanged(nameof(HasCounts));
        NotesFace = Face(Card.Notes);
        DeriveNotes();
        IsGone = !Card.Synced;
        Footer = Parts();
        OnChanged(nameof(FooterText));
        AccessibleName = Spoken();
        DeriveRow();
    }

    private static string? Face(string? note)
    {
        var line = note?.Split('\n')[0].Trim();
        if (string.IsNullOrEmpty(line))
        {
            return null;
        }

        return line.Length <= Labels.ProjectNoteFaceMax ? line : line[..(Labels.ProjectNoteFaceMax - 1)].TrimEnd() + "…";
    }

    private List<string> Parts()
    {
        var parts = new List<string>();
        var finished = Card.FinishedAt is not null;
        if (Card.FinishedAt is { } at)
        {
            parts.Add(Labels.ProjectFinishedOn(Card.State, at));
        }

        if (Card.Lead is { } lead)
        {
            parts.Add(Labels.ProjectLead(lead.You, lead.Name is { } name ? UntrustedText.Line(name) : null));
        }

        if (!finished && Card.Target is { } target)
        {
            parts.Add(Labels.ProjectTarget(target));
        }

        if (Card.Repos.Count > 0)
        {
            parts.Add(Labels.ProjectRepos(Card.Repos));
        }

        if (Card.LastActivity is { } activity)
        {
            parts.Add(Labels.ProjectActive(_clock.GetUtcNow() - activity));
        }

        return parts;
    }

    private string Spoken()
    {
        var parts = new List<string> { Name, StateWord };
        if (HealthWord is not null)
        {
            parts.Add(HealthWord);
        }

        if (!Card.Counting && Card.OpenIssues is { } issues)
        {
            parts.Add(Labels.ProjectOpenIssues(issues));
        }

        if (Card.OpenPrs is { } prs && Card.Repos.Count > 0)
        {
            parts.Add(Labels.ProjectOpenPrs(prs));
        }

        return string.Join(", ", parts);
    }
}
