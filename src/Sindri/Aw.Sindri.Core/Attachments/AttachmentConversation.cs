using Aw.Sindri.Core.Ids;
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
        ? launches.Where(l => l.SessionId == id || l.ReportedSessionId == id).MinBy(static l => l.Sequence)
        : null;
}
