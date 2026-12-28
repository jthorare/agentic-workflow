using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'board_card_wake' block (issue 5979): a red pull request, or with 'event' set to 'conflict' one that conflicts with its base, wakes the agent of its card. It leaves by 'told' when the card's own agent gets the message, by 'start' when the card has no agent to go on
/// and the workflow has to start one, and by 'skip' when nobody has to be woken. A branch with no edge ends the run as succeeded.
/// With 'event' set to 'comment' a new comment wakes it, under the key in 'eventKey'; a 'body' that holds <see cref="AgentMarker"/> is an agent's own reply and wakes nobody.
/// While its answer says <see cref="AskAgainField"/>, the workflow parks on a Temporal timer and runs the block again, as it does for 'pr_wait'.
/// </summary>
/// <param name="boards">Finds the card and tells its agent.</param>
public sealed class BoardCardWakeBlock(IBoardWakePort boards) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "board_card_wake";

    /// <summary>The output that holds the branch taken; a later run reads it to wake once per commit.</summary>
    public const string OutcomeField = "outcome";

    /// <summary>The output that says nobody can be woken now and the run has to ask again.</summary>
    public const string AskAgainField = "askAgain";

    /// <summary>The output that holds the key of the message asked about; a later run reads it to tell one conflict once.</summary>
    public const string EventKeyField = "eventKey";

    /// <summary>What an agent ends its own comments with, so that they wake no agent.</summary>
    public const string AgentMarker = "<!-- sindri-agent -->";

    private const string ConflictEvent = "conflict";
    private const string CommentEvent = "comment";
    private const string CommentPrefix = "comment:";
    private const string EventProblem = "Use 'checks', 'conflict' or 'comment'";
    private const string KeyProblem = "Use 'comment:' followed by the comment's delivery id";
    private const string LoginProblem = "Use the login of the comment's writer or a reference to it";
    private const string BotSuffix = "[bot]";

    /// <summary>The seconds between two asks.</summary>
    public const int AskEverySeconds = 300;

    /// <summary>How long a run asks: 12 hours, which is at most 144 asks, so the run's history stays small.</summary>
    public const int AskForSeconds = 43200;

    private const string PrProblem = "Use a pull request as 'owner/repo#number' or a reference to one";
    private const string ShaProblem = "Use the pull request's head commit (7 to 64 hex characters) or a reference to one";

    private static readonly BlockOutputs _outputs = new(
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [OutcomeField] = "string",
            ["cardId"] = "string",
            ["reason"] = "string",
            [AskAgainField] = "boolean",
            [EventKeyField] = "string",
        },
        [Name(BoardWakeBranch.Start), Name(BoardWakeBranch.Told), Name(BoardWakeBranch.Skip)]);

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Wake the card's agent";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("pr", BlockFieldType.Text, Caption: "Pull request"),
        new("headSha", BlockFieldType.Text, Required: false, Caption: "Head commit"),
        new("event", BlockFieldType.Text, Required: false, Caption: "Event"),
        new("eventKey", BlockFieldType.Text, Required: false, Caption: "Comment key"),
        new("body", BlockFieldType.Text, Required: false, Caption: "Comment text"),
        new("commenter", BlockFieldType.Text, Required: false, Caption: "Commenter"),
    ]);

    /// <inheritdoc />
    public string Example => """{"pr":"{{trigger.payload.pr}}","headSha":"{{trigger.payload.headSha}}"}""";

    /// <summary>The name of a branch, on the node's output and in its 'outcome' field.</summary>
    /// <param name="branch">The branch.</param>
    /// <returns>'start', 'told' or 'skip'.</returns>
    public static string Name(BoardWakeBranch branch) => branch switch
    {
        BoardWakeBranch.Start => "start",
        BoardWakeBranch.Told => "told",
        BoardWakeBranch.Skip => "skip",
        _ => "skip",
    };

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        if (ConfigValues.Text(config["pr"]) is not { } pr || !(ConfigValues.IsReference(pr) || BoardPr.TryParse(pr, out _, out _)))
        {
            problems.Add(("pr", PrProblem));
        }

        if (CheckSubject(config) is { } problem)
        {
            problems.Add(problem);
        }

        if (CheckCommenter(config) is { } unnamed)
        {
            problems.Add(unnamed);
        }

        if (config["event"] is { } set && ConfigValues.Text(set) is not ("checks" or ConflictEvent or CommentEvent))
        {
            problems.Add(("event", EventProblem));
        }

        return problems;
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var read = Ask(context);
        if (read.IsError)
        {
            return read.Error;
        }

        var ask = read.Value;
        if (ask.Comment && IsAgentReply(ConfigValues.Text(context.Config["body"])))
        {
            return Done(new BoardWoken(BoardWakeBranch.Skip, Card: null, "an agent wrote this comment") { EventKey = ask.EventKey });
        }

        var woken = await boards.Wake(ask, cancellationToken).ConfigureAwait(false);
        if (woken.IsError)
        {
            return woken.Error;
        }

        return Done(woken.Value);
    }

    // the question to the port, from the node's values
    private static Result<BoardWakeAsk> Ask(BlockContext context)
    {
        if (!BoardPr.TryParse(ConfigValues.Text(context.Config["pr"]), out var repo, out var number))
        {
            return SindriErrors.GraphBlockFailed.With($"{TypeName}: {PrProblem}");
        }

        var comment = IsComment(context.Config);
        var key = comment ? ConfigValues.Text(context.Config["eventKey"]) ?? string.Empty : string.Empty;
        var sha = comment ? string.Empty : ConfigValues.Text(context.Config["headSha"]) ?? string.Empty;
        var commenter = comment ? ConfigValues.Text(context.Config["commenter"]) ?? string.Empty : string.Empty;
        if (Wrong(comment, key, sha, commenter) is { } problem)
        {
            return SindriErrors.GraphBlockFailed.With($"{TypeName}: {problem}");
        }

        return new BoardWakeAsk(context.RunId, context.Node, BoardPr.Format(repo, number), sha)
        {
            Conflict = string.Equals(ConfigValues.Text(context.Config["event"]), ConflictEvent, StringComparison.Ordinal),
            Comment = comment,
            CommentKey = key,
            Commenter = commenter,
        };
    }

    // why: the line tells the agent whose comments to act on, so without a login there is no line: never "all of them"
    private static string? Wrong(bool comment, string key, string sha, string commenter) => comment
        ? !IsCommentKey(key) ? KeyProblem : IsLogin(commenter) ? null : LoginProblem
        : IsCommit(sha) ? null : ShaProblem;

    private static BlockResult Done(BoardWoken woken)
    {
        var branch = Name(woken.Branch);
        return new BlockResult(
            new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
            {
                [OutcomeField] = branch,
                ["cardId"] = woken.Card?.Value ?? string.Empty,
                ["reason"] = woken.Reason,
                [AskAgainField] = woken.AskAgain,
                [EventKeyField] = woken.EventKey,
            },
            [branch]);
    }

    // what the message is about: a comment's key, else the commit
    private static (string Field, string Problem)? CheckSubject(JsonObject config)
    {
        var (field, problem) = IsComment(config) ? ("eventKey", KeyProblem) : ("headSha", ShaProblem);
        return ConfigValues.Text(config[field]) is { } value && (ConfigValues.IsReference(value) || (IsComment(config) ? IsCommentKey(value) : IsCommit(value)))
            ? null
            : (field, problem);
    }

    /// <summary>
    /// Whether an agent wrote the comment: its last line that is no quote ends with <see cref="AgentMarker"/>. Agents answer with the owner's account, so only the mark tells their replies from the owner's words.
    /// A person who quotes an agent, or names the mark in the middle of a text, is heard.
    /// </summary>
    /// <param name="body">The comment's text.</param>
    /// <returns>True for an agent's own comment.</returns>
    public static bool IsAgentReply(string? body) =>
        body?.Split('\n').Select(static l => l.Trim()).LastOrDefault(static l => l.Length > 0 && l[0] != '>')?.EndsWith(AgentMarker, StringComparison.Ordinal) == true;

    private static (string Field, string Problem)? CheckCommenter(JsonObject config) =>
        !IsComment(config) || (ConfigValues.Text(config["commenter"]) is { } login && (ConfigValues.IsReference(login) || IsLogin(login))) ? null : ("commenter", LoginProblem);

    // why: the login goes into the line an agent reads
    private static bool IsLogin(string login)
    {
        var name = login.EndsWith(BotSuffix, StringComparison.Ordinal) ? login[..^BotSuffix.Length] : login;
        return name.Length is > 0 and <= 39 && name.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-');
    }

    private static bool IsComment(JsonObject config) => string.Equals(ConfigValues.Text(config["event"]), CommentEvent, StringComparison.Ordinal);

    private static bool IsCommentKey(string key) => key.StartsWith(CommentPrefix, StringComparison.Ordinal) && key.Length > CommentPrefix.Length;

    private static bool IsCommit(string text) => text.Length is >= 7 and <= 64 && text.All(char.IsAsciiHexDigit);
}
