using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// The 'skill-sessions' source (issue 4966, issue 5250): each 'run_skill' session that sits at its prompt because it asked the owner something or stopped without a
/// result. The ask comes from the launch's row ('launch.owner-waiting'), and the launch's files say whether the session still sits there: the engine's marker is set, no
/// turn runs and nobody took the session over. A session that starts a turn again is only not reported, since a background task's notice starts one too; an ended
/// session is reported as answered. The facts version is the ledger sequence of the ask, so the next turn that stops is a new ask of the same decision. Only an
/// 'ask_owner' node writes a workflow question, so a 'run_skill' node never has both rows.
/// </summary>
/// <param name="files">The launches with files on disk, and what their hooks and the engine marked.</param>
/// <param name="launches">The 'launches' view.</param>
/// <param name="views">The item a launch works for.</param>
/// <param name="scrubber">Scrubs the question before it reaches a row.</param>
internal sealed class SkillSessionSource(ILaunchFiles files, ILaunchViews launches, IViewReader views, ITextScrubber scrubber) : IHomeDecisionSource
{
    /// <summary>The source's name.</summary>
    internal const string SourceName = "skill-sessions";

    /// <summary>The 'asking' reason weight (home spec §4.2 defaults).</summary>
    internal const int Weight = 6;

    /// <summary>The longest question a title carries.</summary>
    internal const int TitleChars = 160;

    /// <summary>How long a turn that ended after the last recorded ask must stand before it counts: the engine reads the turn's result in that time, and may find it finished.</summary>
    internal static readonly TimeSpan Settle = TimeSpan.FromMinutes(1);

    public string Name => SourceName;

    public async ValueTask<HomeSourceResult> Read(IReadOnlyList<HomeRow> held, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(held);
        if (!TryLaunches(out var ids, out var fileProblem))
        {
            return HomeSourceResult.Failed(SourceName, fileProblem);
        }

        var loaded = new Dictionary<LaunchId, LaunchRow?>();
        var waiting = await Waiting(ids, loaded, now, cancellationToken).ConfigureAwait(false);
        var ended = waiting.IsError ? waiting : await Ended(held, loaded, cancellationToken).ConfigureAwait(false);
        return ended.IsError
            ? HomeSourceResult.Failed(SourceName, "the launches view could not be read: " + ended.Error.Code)
            : HomeSourceResult.Good(SourceName, [.. waiting.Value, .. ended.Value]);
    }

    // The launches with files on disk; an unreadable folder fails the source instead of returning an empty list that would clear open rows.
    private bool TryLaunches(out IReadOnlyList<LaunchId> ids, out string problem)
    {
        try
        {
            ids = files.Launches();
            problem = string.Empty;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ids = [];
            problem = "the launch files could not be read: " + e.Message;
            return false;
        }
    }

    // The sessions that sit at their prompt now; each fetched launch is cached in 'loaded' so Ended does not read it twice.
    private async ValueTask<Result<List<HomeSighting>>> Waiting(IReadOnlyList<LaunchId> ids, Dictionary<LaunchId, LaunchRow?> loaded, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sightings = new List<HomeSighting>();
        foreach (var id in ids.Where(files.OwnerWaiting))
        {
            var row = await LaunchOf(id, loaded, cancellationToken).ConfigureAwait(false);
            if (row.IsError)
            {
                return row.Error;
            }

            if (row.Value is { Live: true, OwnerWait: { } wait, Step: { Run: { } run, Node: not null } } launch && Sits(id, wait, now))
            {
                sightings.Add(Sighting(launch, wait, run, await ItemOf(launch.Item, cancellationToken).ConfigureAwait(false), now));
            }
        }

        return sightings;
    }

    // The held rows whose session ended: the ledger says so, so nobody waits there any more.
    private async ValueTask<Result<List<HomeSighting>>> Ended(IReadOnlyList<HomeRow> held, Dictionary<LaunchId, LaunchRow?> loaded, CancellationToken cancellationToken)
    {
        var sightings = new List<HomeSighting>();
        foreach (var row in held)
        {
            foreach (var surface in (row.Decision?.Surfaces ?? []).Where(static s => string.Equals(s.Source, SourceName, StringComparison.Ordinal)))
            {
                if (!LaunchId.TryFrom(surface.Ref, out var id))
                {
                    continue;
                }

                var launch = await LaunchOf(id, loaded, cancellationToken).ConfigureAwait(false);
                if (launch.IsError)
                {
                    return launch.Error;
                }

                if (launch.Value?.Ended is not null)
                {
                    sightings.Add(HomeSighting.AnsweredOf(row, surface));
                }
            }
        }

        return sightings;
    }

    // Reads a launch row once per pass.
    private async ValueTask<Result<LaunchRow?>> LaunchOf(LaunchId id, Dictionary<LaunchId, LaunchRow?> loaded, CancellationToken cancellationToken)
    {
        if (loaded.TryGetValue(id, out var cached))
        {
            return cached;
        }

        var read = await launches.Get(id, cancellationToken).ConfigureAwait(false);
        if (read.IsSuccess)
        {
            loaded[id] = read.Value;
        }

        return read;
    }

    // Whether the session sits at its prompt over this ask: a turn ended, none runs since, no prompt answered it, and no person holds the session already.
    private bool Sits(LaunchId id, LaunchOwnerWait wait, DateTimeOffset now) =>
        !files.TakenOver(id) && !wait.PromptedPast(files.OwnerPromptedAt(id)) && files.TurnEndedAt(id) is { } turn && (turn <= wait.At || now - turn >= Settle);

    // The item the launch works for; null when it can't be read: the session shows all the same, without a card.
    private async ValueTask<ItemRow?> ItemOf(ItemId item, CancellationToken cancellationToken)
    {
        var row = await views.Get<ItemRow>(ViewNames.Items, item.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError ? null : row.Value;
    }

    private HomeSighting Sighting(LaunchRow launch, LaunchOwnerWait wait, string run, ItemRow? item, DateTimeOffset now) =>
        new(
            HomeDecisionIdentity.Launch(launch.Id.Value),
            new HomeSurface(SourceName, launch.Id.Value),
            Row(launch, wait, run, now) with { Repo = launch.Repo ?? item?.Repo },
            new HomeDecisionFacts(Version: wait.Sequence.ToString(CultureInfo.InvariantCulture)),
            HomeUrgency.Blocking,
            wait.Text is null ? "Look at the session" : "Answer the skill's question",
            CardHint: new HomeCardHint(Session: launch.ResumableId?.Value, IssueKey: item?.Alias?.Value));

    private HomeRow Row(LaunchRow launch, LaunchOwnerWait wait, string run, DateTimeOffset now) =>
        new(
            HomeRowId.From("sindri:launch:" + launch.Id.Value),
            Version: 1,
            HomeKind.AgentAsking,
            HomeGroup.NeedsYou,
            wait.Text is { } question ? SafeText.Clean(scrubber, question, TitleChars) : Stopped(wait.Reason),
            [new HomeFact(HomeFactKind.Why, wait.Text is null ? "stopped" : "asking"), new HomeFact(HomeFactKind.Ref, run), new HomeFact(HomeFactKind.From, "workflow " + run.Split('@')[0])],
            WaitsOn: "you",
            wait.At,
            new HomeRank(Blocks: 0, Weight, SinceRank: 0, Position: 0),
            BlocksList: [],
            HomeRowId.TryFrom("sindri:run:" + run, out var runLink) ? [new HomeLink("run", runLink, Title: null)] : [],
            HomeState.Open,
            SnoozeUntil: null,
            DoneAt: null,
            Actions: ["open-session", "open-run"],
            new HomeSource(SourceName, now, Connection: null));

    private static string Stopped(string reason) => reason switch
    {
        "unreadable" => "A skill session stopped with a result Sindri can't read",
        "skillUpdated" => "A skill session stopped: its skill changed while it ran",
        _ => "A skill session stopped without a result",
    };
}
