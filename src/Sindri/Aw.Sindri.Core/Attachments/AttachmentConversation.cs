using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Core.Attachments;

/// <summary>A resumed conversation names the paths it was given before, so it keeps the folder of the launch that began it.</summary>
public static class AttachmentConversation
{
    /// <summary>The first launch of a conversation, or null when no launch had it.</summary>
    /// <param name="launches">Every launch.</param>
    /// <param name="conversation">The session id of the conversation, or null for none.</param>
    /// <returns>The launch.</returns>
    public static LaunchRow? First(IEnumerable<LaunchRow> launches, SessionId? conversation) => conversation is { } id
        ? Started(launches).Where(l => l.SessionId == id || l.ReportedSessionId == id).MinBy(static l => l.RequestedAt)
        : null;

    /// <summary>The launch asked for last under one of the names, or null when none has one.</summary>
    /// <param name="launches">Every launch.</param>
    /// <param name="names">The session's name or ids.</param>
    /// <returns>The launch.</returns>
    public static LaunchRow? Latest(IEnumerable<LaunchRow> launches, IReadOnlySet<string> names) =>
        Started(launches).Where(l => LaunchReference.Names(l, names)).MaxBy(static l => l.RequestedAt);

    // why: opening a terminal on a session adds a row with its id and starts nothing: it has no run and no folder of its own
    private static IEnumerable<LaunchRow> Started(IEnumerable<LaunchRow> launches) => launches.Where(static l => l.Mode != LaunchMode.Attach);
}
