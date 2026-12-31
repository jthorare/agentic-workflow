using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

// which live launch a card's message goes to
internal sealed partial class CardReplyTargets
{
    /// <summary>
    /// The live launch a card's message goes to, or null; an ended one never gets it. A person's reply goes to the agent a person linked last, then to the open run's.
    /// An automatic message (red CI, a review) goes to a run's own agent first, and to a person's linked one only when no run's agent is live.
    /// </summary>
    /// <param name="launches">Every launch.</param>
    /// <param name="run">The card's open run, or null.</param>
    /// <param name="history">The card's history; who wrote a session link says whose it is.</param>
    /// <param name="automatic">Whether Sindri sends this by itself.</param>
    internal static LaunchRow? Pick(IReadOnlyList<LaunchRow> launches, string? run, IReadOnlyList<BoardCardHistoryRow> history, bool automatic)
    {
        var live = launches.Where(static l => l.Live).OrderByDescending(static l => l.Sequence).ToList();
        var links = history.Where(CardSessionLinks.IsLink).OrderByDescending(static l => l.Sequence).ToList();
        var ofRun = run is null ? null : live.Find(l => string.Equals(l.Step.Run, run, StringComparison.Ordinal));
        var chosen = links.Where(static l => CardSessionLinks.ByPerson(l.Actor)).Select(l => Linked(launches, [l])).FirstOrDefault(static l => l is not null);
        return automatic
            ? ofRun ?? Linked(launches, links.Where(static l => CardSessionLinks.ByService(l.Actor))) ?? chosen ?? Linked(launches, links)
            : chosen ?? ofRun ?? Linked(launches, links);
    }

    // the newest live launch that one of these links names, or that continues the conversation of one it names
    private static LaunchRow? Linked(IReadOnlyList<LaunchRow> launches, IEnumerable<BoardCardHistoryRow> links)
    {
        // why: IsLink keeps only the lines that name a target
        var sessions = links.Select(static l => CardSessionLinks.Id(BoardCardTarget.Reference(l.Target!))).ToHashSet(StringComparer.Ordinal);
        var live = launches.Where(static l => l.Live).OrderByDescending(static l => l.Sequence).ToList();
        // why: a launch a link names wins; only when none of them runs does the message follow the conversation into the launch that continues it
        return live.Find(l => CardSessionLinks.Names(l, sessions)) ?? CardSessionLinks.Follow(launches, sessions).Where(static l => l.Live).OrderByDescending(static l => l.Sequence).FirstOrDefault();
    }
}
