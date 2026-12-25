using System.Text.Json.Nodes;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// What the comment thread tests share: the writable ENG-12 golden with a reply added under Sam's comment (its two comments are Sam's, newest, and Sindri's), the issue sheet opened on it,
/// and what the panel asked focus for.
/// </summary>
internal sealed class ThreadedCommentFixture
{
    /// <summary>Sam's comment: the newest top-level comment of the golden.</summary>
    internal const string Sam = "00000000-0000-4000-8000-0000000000f2";

    /// <summary>Sindri's comment: the older top-level comment of the golden.</summary>
    internal const string Run = "00000000-0000-4000-8000-0000000000f1";

    /// <summary>The reply the fixture adds under Sam's comment.</summary>
    internal const string Agreed = "00000000-0000-4000-8000-0000000000f4";

    /// <summary>The comment the "applied" golden answers a post with.</summary>
    internal const string Posted = "00000000-0000-4000-8000-0000000000f3";

    internal ThreadedCommentFixture()
    {
        Issue = LinearIssueEditFixture.Issue("writable");
        Add(Agreed, Sam, "Agreed, midnight UTC.", "2025-12-31T23:45:00.0000000Z");
        Edit.Serve(Issue);
    }

    internal LinearIssueEditFixture Edit { get; } = new();

    /// <summary>The served issue, to edit before <see cref="Opened"/> or before a refresh (then <see cref="Serve"/>).</summary>
    internal JsonObject Issue { get; }

    internal List<(string Root, CommentThreadFocus Where)> Focus { get; } = [];

    /// <summary>Adds a reply to the served issue.</summary>
    internal void Add(string id, string parent, string body, string createdAt) =>
        Issue["comments"]!.AsArray().Add(new JsonObject
        {
            ["id"] = id,
            ["author"] = new JsonObject { ["id"] = "00000000-0000-4000-8000-0000000000a1", ["name"] = "Joi Example" },
            ["createdAt"] = createdAt,
            ["body"] = body,
            ["sindri"] = false,
            ["parentId"] = parent,
        });

    /// <summary>Serves the issue as it stands now.</summary>
    internal void Serve() => Edit.Serve(Issue);

    /// <summary>Opens ENG-12 and hands back its comment panel.</summary>
    internal async Task<ThreadedCommentPanelViewModel> Opened(CancellationToken token)
    {
        var sheet = await Edit.Opened(token);
        sheet.Threads.FocusRequested += (_, e) => Focus.Add((e.Thread.RootId, e.Where));
        return sheet.Threads;
    }

    /// <summary>Opens ENG-12 and types a reply under Sam's comment.</summary>
    internal async Task<CommentThreadViewModel> Typed(string reply, CancellationToken token)
    {
        _ = await Opened(token);
        var thread = Thread(Sam);
        thread.StartReply();
        thread.ReplyText = reply;
        return thread;
    }

    /// <summary>The thread a comment id starts.</summary>
    internal CommentThreadViewModel Thread(string root) => Edit.Sheet.Threads.Threads.Single(t => string.Equals(t.RootId, root, StringComparison.Ordinal));

    /// <summary>A comment's body as one string.</summary>
    internal static string Text(LinearCommentViewModel comment) => string.Join('\n', comment.Lines.Select(l => l.Text));
}
