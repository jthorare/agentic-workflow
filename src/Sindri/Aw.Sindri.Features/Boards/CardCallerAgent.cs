using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Says which lines the calling agent session answers for (issue 6774).</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardCallerAgent(ICallerContextAccessor callers, IBoardViewReader views)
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

    /// <summary>The launch that answers for a line sent to the launch <paramref name="sent"/>: the newest started one of its conversation.</summary>
    internal static string Speaker(IReadOnlyList<LaunchRow> launches, string sent)
    {
        var chain = ChainFrom(launches, sent);
        return launches.Where(l => chain.Contains(l.Id.Value) && l.StartedProcess)
            .OrderByDescending(static l => l.RequestedAt).ThenByDescending(static l => l.Sequence)
            .Select(static l => l.Id.Value).FirstOrDefault() ?? sent;
    }

    internal sealed record Caller(string Launch, IReadOnlyList<LaunchRow> Launches)
    {
        // why: resumes and Sindri-written handovers continue the same skill stay; the newest started launch in that chain speaks for it
        internal bool SpeaksFor(string sent) => string.Equals(Speaker(Launches, sent), Launch, StringComparison.Ordinal);
    }

    private static HashSet<string> ChainFrom(IReadOnlyList<LaunchRow> launches, string sent)
    {
        var chain = new HashSet<string>(StringComparer.Ordinal) { sent };
        var conversations = launches.Where(l => string.Equals(l.Id.Value, sent, StringComparison.Ordinal))
            .Select(static l => l.ResumableId?.Value).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var added = true;
        while (added)
        {
            added = false;
            foreach (var row in launches)
            {
                if (!chain.Contains(row.Id.Value) && Continues(row, chain, conversations))
                {
                    _ = chain.Add(row.Id.Value);
                    if (row.ResumableId is { } session)
                    {
                        _ = conversations.Add(session.Value);
                    }

                    added = true;
                }
            }
        }

        return chain;
    }

    private static bool Continues(LaunchRow row, HashSet<string> chain, HashSet<string> conversations) =>
        (row.Resumes is { } resumed && chain.Contains(resumed.Value))
        || (row.TakesOverFrom is { } from && chain.Contains(from.Value))
        || (row.ResumableId is { } session && conversations.Contains(session.Value));
}
