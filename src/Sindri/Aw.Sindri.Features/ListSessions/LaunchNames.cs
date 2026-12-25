using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>What to call a session a workflow run started (issue 6446): the run's card, else its workflow, where it would read as a launch id.</summary>
internal static class LaunchNames
{
    private const int NameLimit = 80;

    /// <summary>The name of each launch that belongs to a run; a run or card that can't be read still has the workflow's name.</summary>
    internal static async ValueTask<IReadOnlyDictionary<LaunchId, string>> Of(IViewReader views, ITextScrubber scrubber, IReadOnlyDictionary<LaunchId, LaunchStep> steps, CancellationToken cancellationToken)
    {
        var names = new Dictionary<LaunchId, string>();
        foreach (var (launch, step) in steps)
        {
            if (step.Run is { Length: > 0 } run)
            {
                var name = scrubber.Scrub(await Card(views, run, cancellationToken).ConfigureAwait(false) ?? "workflow " + run.Split('@')[0]).Trim();
                names[launch] = name.Length > NameLimit ? name[..NameLimit] : name;
            }
        }

        return names;
    }

    /// <summary>The row under its name, when it has no title of its own or only its launch's session name.</summary>
    internal static SessionRow Named(SessionRow row, IReadOnlyDictionary<LaunchId, string> names) =>
        row.LaunchId is { } launch && names.TryGetValue(launch, out var name)
        && (row.Title is null || row.Title.Contains(LaunchSessionName.For(launch), StringComparison.Ordinal))
            ? row with { Title = name }
            : row;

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

        return card.IssueKey is { Length: > 0 } key ? Tag(key) + " " + card.Title : card.Title;
    }

    // why: the board draws a GitHub issue's 'GH-42' as '#42'
    private static string Tag(string key) => key.StartsWith("GH-", StringComparison.OrdinalIgnoreCase) && key.Length > 3 ? "#" + key[3..] : key;
}
