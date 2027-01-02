using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.ViewModels.Wall;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>What a waiting session's pane says in the line over its terminal: what it waits for, and the repo.</summary>
/// <param name="Text">The line; empty for a session that waits for nothing, or whose computer doesn't say what for.</param>
/// <param name="Spoken">The whole sentence, which a screen reader says.</param>
internal sealed record PaneAsk(string Text, string Spoken)
{
    /// <summary>Gets the line of a pane that shows none.</summary>
    internal static PaneAsk None { get; } = new(string.Empty, string.Empty);

    private static (string Short, string Full) Question => ("Answer a question", "Waits for your answer");

    /// <summary>The line of a session.</summary>
    /// <param name="session">The session as the last read says it.</param>
    /// <returns>The line.</returns>
    internal static PaneAsk Of(SessionRowView session) =>
        string.Equals(session.State, "asking", StringComparison.Ordinal) && session.Asking is { } asking
            ? Say(RepoName(session.Repo), Words(asking))
            : None;

    private static PaneAsk Say(string repo, (string Short, string Full) words) =>
        repo.Length == 0 ? new(words.Short, words.Full) : new($"{words.Short} · {repo}", $"In {repo}. {words.Full}");

    // why: one line holds what shows, so the action comes first and is short; a screen reader gets the sentence
    private static (string Short, string Full) Words(SessionAskingView asking)
    {
        var tool = WallSanitizer.Clean(asking.Tool);
        return asking.Reason switch
        {
            // why: an agent's own question can arrive as a tool that waits for approval
            "input" => Question,
            "approval" when string.Equals(tool, "AskUserQuestion", StringComparison.Ordinal) => Question,
            "approval" when tool.Length > 0 => ($"Approve {tool}?", $"Waits for your approval: {tool}"),
            "approval" => ("Needs your approval", "Waits for your approval"),
            "auth" => ("Sign in", "Waits for a sign-in"),
            _ => ("Needs you", "Waits for you"),
        };
    }

    // as the desktop's Wall names it: what follows the owner
    private static string RepoName(string? repo)
    {
        var name = WallSanitizer.Clean(repo);
        return name[(name.LastIndexOf('/') + 1)..];
    }
}
