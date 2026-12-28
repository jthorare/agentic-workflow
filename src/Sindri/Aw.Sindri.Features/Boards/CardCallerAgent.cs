using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Says which lines the calling agent session answers for (issue 6774).</summary>
internal sealed class CardCallerAgent(ICallerContextAccessor callers, IViewReader views)
{
    internal async ValueTask<Result<Caller>> Read(CancellationToken cancellationToken)
    {
        if (callers.Current is not { Class: CallerClass.Session, Launch: { } launch })
        {
            return SindriErrors.InvalidInput.With("only a card's own agent reports its skill; nothing changed");
        }

        var launches = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        return launches.IsError ? launches.Error : new Caller(launch.Value, launches.Value);
    }

    internal sealed record Caller(string Launch, IReadOnlyList<LaunchRow> Launches)
    {
        // why: a resumed agent is a new launch in the same conversation; the newest one speaks for it, as for the rest of the card
        internal bool SpeaksFor(string sent)
        {
            // why: the links name a launch by its session name, not by its id
            var names = Launches.Where(l => string.Equals(l.Id.Value, sent, StringComparison.Ordinal)).Select(static l => LaunchSessionName.For(l.Id)).ToHashSet(StringComparer.Ordinal);
            var newest = CardSessionLinks.Follow(Launches, names)
                .Where(static l => l.StartedProcess).OrderByDescending(static l => l.Sequence).Select(static l => l.Id.Value).FirstOrDefault();
            return string.Equals(newest ?? sent, Launch, StringComparison.Ordinal);
        }
    }
}
