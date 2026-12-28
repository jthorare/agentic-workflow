using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.ViewModels.Wall;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>What a waiting session's pane says under its name: the repo, and what it waits for.</summary>
/// <param name="Text">The line; empty for a session that waits for nothing, or whose computer doesn't say what for.</param>
/// <param name="Spoken">The line as a screen reader says it.</param>
internal sealed record PaneAsk(string Text, string Spoken)
{
    /// <summary>Gets the line of a pane that shows none.</summary>
    internal static PaneAsk None { get; } = new(string.Empty, string.Empty);

    /// <summary>The line of a session.</summary>
    /// <param name="session">The session as the last read says it.</param>
    /// <returns>The line.</returns>
    internal static PaneAsk Of(SessionRowView session) =>
        string.Equals(session.State, "asking", StringComparison.Ordinal) && session.Asking is { } asking
            ? Say(RepoName(session.Repo), Waits(asking))
            : None;

    private static PaneAsk Say(string repo, string waits) =>
        repo.Length == 0 ? new(waits, waits) : new($"{repo} · {waits}", $"In {repo}. {waits}");

    private static string Waits(SessionAskingView asking)
    {
        var words = asking.Reason switch
        {
            "approval" => "Waits for your approval",
            "input" => "Waits for your answer",
            "auth" => "Waits for a sign-in",
            _ => "Waits for you",
        };
        var tool = WallSanitizer.Clean(asking.Tool);
        return tool.Length == 0 ? words : $"{words}: {tool}";
    }

    // as the desktop's Wall names it: what follows the owner
    private static string RepoName(string? repo)
    {
        var name = WallSanitizer.Clean(repo);
        return name[(name.LastIndexOf('/') + 1)..];
    }
}
