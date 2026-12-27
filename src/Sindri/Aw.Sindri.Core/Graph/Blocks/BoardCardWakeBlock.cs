using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'board_card_wake' block (issue 5979): a red pull request wakes the agent of its card. It leaves by 'told' when the card's own agent gets the message, by 'start' when the card has no agent to go on
/// and the workflow has to start one, and by 'skip' when nobody has to be woken. A branch with no edge ends the run as succeeded.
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
        new("headSha", BlockFieldType.Text, Caption: "Head commit"),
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

        if (ConfigValues.Text(config["headSha"]) is not { } sha || !(ConfigValues.IsReference(sha) || IsCommit(sha)))
        {
            problems.Add(("headSha", ShaProblem));
        }

        return problems;
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!BoardPr.TryParse(ConfigValues.Text(context.Config["pr"]), out var repo, out var number))
        {
            return SindriErrors.GraphBlockFailed.With($"{TypeName}: {PrProblem}");
        }

        if (ConfigValues.Text(context.Config["headSha"]) is not { } sha || !IsCommit(sha))
        {
            return SindriErrors.GraphBlockFailed.With($"{TypeName}: {ShaProblem}");
        }

        var woken = await boards.Wake(new BoardWakeAsk(context.RunId, context.Node, BoardPr.Format(repo, number), sha), cancellationToken).ConfigureAwait(false);
        if (woken.IsError)
        {
            return woken.Error;
        }

        var branch = Name(woken.Value.Branch);
        return new BlockResult(
            new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
            {
                [OutcomeField] = branch,
                ["cardId"] = woken.Value.Card?.Value ?? string.Empty,
                ["reason"] = woken.Value.Reason,
                [AskAgainField] = woken.Value.AskAgain,
            },
            [branch]);
    }

    private static bool IsCommit(string text) => text.Length is >= 7 and <= 64 && text.All(char.IsAsciiHexDigit);
}
