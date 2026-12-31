using System.Globalization;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Guards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Launches;

/// <summary>Names for sessions linked to a card, PR or workflow run.</summary>
public static class LaunchNames
{
    private const int NameLimit = 80;

    /// <summary>The name of each launch that belongs to a run; a run or card that can't be read still has the workflow's name.</summary>
    /// <param name="views">The views with the runs and the cards.</param>
    /// <param name="scrubber">Cleans a name before it is shown.</param>
    /// <param name="steps">The steps of the launches about to be served.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The names by launch id.</returns>
    public static async ValueTask<IReadOnlyDictionary<LaunchId, string>> Of(IViewReader views, ITextScrubber scrubber, IReadOnlyDictionary<LaunchId, LaunchStep> steps, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(views);
        ArgumentNullException.ThrowIfNull(scrubber);
        ArgumentNullException.ThrowIfNull(steps);
        var names = new Dictionary<LaunchId, string>();
        var runs = new Dictionary<string, string>(StringComparer.Ordinal);   // a run's launches share one read of it and its card
        foreach (var (launch, step) in steps)
        {
            if (step.Run is { Length: > 0 } run)
            {
                if (!runs.TryGetValue(run, out var name))
                {
                    name = await Card(views, run, cancellationToken).ConfigureAwait(false) ?? ("workflow " + CallDepth.SlugOf(run));
                    name = SafeText.Clean(scrubber, name, NameLimit);
                    runs[run] = name;
                }

                names[launch] = name;
            }
        }

        return names;
    }

    /// <summary>The row under its name, when it has no title of its own or only its launch's session name.</summary>
    /// <param name="row">The session's row.</param>
    /// <param name="names">The names by launch id.</param>
    /// <returns>The row, renamed when the rule says so.</returns>
    public static SessionRow Named(SessionRow row, IReadOnlyDictionary<LaunchId, string> names)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(names);
        return row.LaunchId is { } launch && names.TryGetValue(launch, out var name)
            && (row.Title is null || row.Title.Contains(LaunchSessionName.For(launch), StringComparison.Ordinal))
                ? row with { Title = name }
                : row;
    }

    // A direct launch is linked as provider/snd-LCH-… before the collector knows its eventual session id.
    internal static async ValueTask<SessionRow> WithCard(IViewReader views, ITextScrubber scrubber, SessionRow row, CancellationToken cancellationToken)
    {
        if (row.Launch is { Run: not null } or { Instance: not null })
        {
            return row;
        }

        var (id, pr) = await Binding(views, row, cancellationToken).ConfigureAwait(false);
        if (id is { } cardId)
        {
            var found = await views.Get<BoardCardRow>(ViewNames.BoardCards, cardId.Value, cancellationToken).ConfigureAwait(false);
            if (found.IsSuccess && found.Value is { Archived: false, Removed: false } card)
            {
                return row with { Title = SafeText.Clean(scrubber, CardTitle(card), NameLimit), BoardAgent = true };
            }
        }

        return BoardPr.TryParse(pr, out _, out var number)
            ? row with { Title = string.Create(CultureInfo.InvariantCulture, $"PR #{number}") }
            : row;
    }

    private static async ValueTask<(BoardCardId? Card, string? Pr)> Binding(IViewReader views, SessionRow row, CancellationToken cancellationToken)
    {
        var reference = row.LaunchId is { } launch ? LaunchSessionName.Ref(row.Provider, launch) : row.Ref;
        var id = await Linked(views, reference, cancellationToken).ConfigureAwait(false);
        if (id is null && !string.Equals(reference, row.Ref, StringComparison.Ordinal))
        {
            id = await Linked(views, row.Ref, cancellationToken).ConfigureAwait(false);
        }

        if (id is not null)
        {
            return (id, null);
        }

        var bound = await views.Get<SessionLinkRow>(ViewNames.SessionLinks, row.Id.Value, cancellationToken).ConfigureAwait(false);
        return bound.IsSuccess && bound.Value is { } link ? (link.Card, link.PrimaryPr) : default;
    }

    private static async ValueTask<BoardCardId?> Linked(IViewReader views, string reference, CancellationToken cancellationToken)
    {
        if (BoardCardTarget.Of(BoardCardLinkKind.Session, reference) is not { } target)
        {
            return null;
        }

        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, target, cancellationToken).ConfigureAwait(false);
        return lines.IsSuccess ? lines.Value.Where(static l => l.IsHold()).MaxBy(static l => l.Sequence)?.Card : null;
    }

    private static string CardTitle(BoardCardRow card) =>
        BoardPr.TryParse(card.PrimaryPr, out _, out var number)
            ? string.Create(CultureInfo.InvariantCulture, $"PR #{number} {card.Title}")
            : BoardCardNames.Numbered(card.IssueKey, card.Title);

    // The card the run's trigger names, as "#42 Title"; null for a run on no card.
    private static async ValueTask<string?> Card(IViewReader views, string run, CancellationToken cancellationToken)
    {
        var row = await views.Get<WorkflowRunRow>(ViewNames.WorkflowRuns, run, cancellationToken).ConfigureAwait(false);
        if (row.IsError || CardBoundRun.CardOf(row.Value?.Trigger) is not { } id)
        {
            return null;
        }

        var read = await views.Get<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } card)
        {
            return null;
        }

        return CardTitle(card);
    }
}
