using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

// which launches are one conversation
internal sealed partial class CardReplyTargets
{
    /// <summary>The launches of one conversation: the given one and every launch that shares a session id with it.</summary>
    internal async ValueTask<Result<IReadOnlySet<string>>> Conversation(string launch, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        return Results.Success<IReadOnlySet<string>>(Same(listed.Value, launch));
    }

    /// <summary>
    /// Whether a person's message for the agent of <paramref name="meant"/> may go to <paramref name="live"/>: the same conversation, or any agent when
    /// <paramref name="meant"/> failed to start, so the person saw none (issue 6086).
    /// </summary>
    internal async ValueTask<Result<bool>> Reaches(string meant, string live, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        return listed.Value.Any(l => l.State == LaunchState.Failed && string.Equals(l.Id.Value, meant, StringComparison.Ordinal))
            || Same(listed.Value, meant).Contains(live);
    }

    /// <summary>The launch's row, or null.</summary>
    internal ValueTask<Result<LaunchRow?>> Row(LaunchId launch, CancellationToken cancellationToken) => views.Get<LaunchRow>(ViewNames.Launches, launch.Value, cancellationToken);

    /// <summary>Whether the session of an ended launch is really gone: its end is recorded, and its terminal is dead or missing.</summary>
    internal async ValueTask<bool> Gone(LaunchRow row, CancellationToken cancellationToken) =>
        row is { StartedProcess: true, Live: false } && await terminal.Input(row.Id, cancellationToken).ConfigureAwait(false) is TerminalInput.Ended or TerminalInput.Missing;

    private static HashSet<string> Same(IReadOnlyList<LaunchRow> listed, string launch)
    {
        var sessions = Ids(listed.Where(l => string.Equals(l.Id.Value, launch, StringComparison.Ordinal))).ToHashSet(StringComparer.Ordinal);
        return listed.Where(l => Ids([l]).Any(sessions.Contains)).Select(static l => l.Id.Value).Append(launch).ToHashSet(StringComparer.Ordinal);
    }
}
