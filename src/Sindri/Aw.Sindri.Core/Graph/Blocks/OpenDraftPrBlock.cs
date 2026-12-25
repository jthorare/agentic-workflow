using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'open_draft_pr' block (issue 6266): pushes the branch of an agent step of this run and opens a draft pull request for a card, the same way each time, so the run knows the pull request.
/// The node names the step, the card and the texts. It can't name a repository, a branch, a base or a commit: <see cref="IDraftPullPort"/> finds them.
/// The block always asks for a draft, and has no way to mark a pull request ready or to merge it. Its effect is 'checked': a second run looks for the pull request first.
/// </summary>
/// <param name="pulls">Pushes and opens (fenced by <see cref="GraphFence.DraftPull"/> during test runs).</param>
public sealed class OpenDraftPrBlock(IDraftPullPort pulls) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "open_draft_pr";

    /// <summary>The most characters of a title; the rest is cut.</summary>
    public const int MaxTitleCharacters = 200;

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["link"] = "string",
        ["number"] = "number",
        ["branch"] = "string",
        ["sha"] = "string",
        ["outcome"] = "string",
    });

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Open a draft PR";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("from", BlockFieldType.Text, Caption: "Agent step"),
        new("card", BlockFieldType.Text, Caption: "Card ID"),
        new("title", BlockFieldType.Text, Caption: "Title"),
        new("body", BlockFieldType.Text, Required: false, Caption: "Body"),
    ]);

    /// <inheritdoc />
    public string Example => """{"from":"build","card":"{{card.cardId}}","title":"{{card.title}}","body":"{{build.summary}}"}""";

    /// <summary>The remote branch of a card's pull request: 'sindri/' and the card's id. Sindri makes the name, so no node can name main or a protected branch.</summary>
    /// <param name="card">The card.</param>
    /// <returns>The branch name.</returns>
    public static string BranchOf(BoardCardId card) => "sindri/" + card.Value;

    /// <summary>A title as one line: line breaks and other control characters become spaces. The port calls it after the redaction and before the cut (<see cref="Cut"/>).</summary>
    /// <param name="text">The title, already redacted.</param>
    /// <returns>The line; empty when the text holds nothing to show.</returns>
    public static string OneLine(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Join(' ', string.Concat(text.Select(static c => char.IsControl(c) ? ' ' : c)).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>A redacted title cut to <see cref="MaxTitleCharacters"/> characters. Cut after the redaction, so no part of a secret is left at the end; a character of two code units is never split.</summary>
    /// <param name="title">The title, already redacted.</param>
    /// <returns>The title, or its start.</returns>
    public static string Cut(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (title.Length <= MaxTitleCharacters)
        {
            return title;
        }

        return title[..(char.IsHighSurrogate(title[MaxTitleCharacters - 1]) ? MaxTitleCharacters - 1 : MaxTitleCharacters)];
    }

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        if (StepOf(config) is null)
        {
            problems.Add(("from", "Name the agent step of this workflow whose branch goes out; a reference is not allowed"));
        }

        var card = ConfigValues.Text(config["card"]);
        if (string.IsNullOrWhiteSpace(card) || (!ConfigValues.IsReference(card) && !BoardCardId.TryFrom(card.Trim(), out _)))
        {
            problems.Add(("card", "Use a card ID or a reference to one"));
        }

        if (string.IsNullOrWhiteSpace(ConfigValues.Text(config["title"])))
        {
            problems.Add(("title", "Give the pull request a title"));
        }

        return problems;
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var ask = AskOf(context);
        if (ask.IsError)
        {
            return ask.Error;
        }

        var made = await pulls.Publish(ask.Value, cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return made.Error;
        }

        return new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["link"] = made.Value.Link,
            ["number"] = made.Value.Number,
            ["branch"] = made.Value.Branch,
            ["sha"] = made.Value.Sha,
            ["outcome"] = made.Value.Outcome,
        });
    }

    private static Result<DraftPullAsk> AskOf(BlockContext context)
    {
        // why RawConfig: the step is the one the workflow's author wrote, never a value another step produced
        if (StepOf(context.RawConfig) is not { } from)
        {
            return SindriErrors.GraphBlockFailed.With($"{TypeName} needs 'from': the name of an agent step of this workflow, not a reference");
        }

        if (!BoardCardId.TryFrom((ConfigValues.Text(context.Config["card"]) ?? string.Empty).Trim(), out var card))
        {
            return SindriErrors.GraphBlockFailed.With($"{TypeName} needs a valid 'card'");
        }

        // why the text as written: the port redacts it first and makes one line of it after, so a line break can't keep a secret from the redaction
        var title = ConfigValues.Text(context.Config["title"]) ?? string.Empty;
        return OneLine(title).Length == 0
            ? SindriErrors.GraphBlockFailed.With($"{TypeName} needs a 'title'")
            : new DraftPullAsk(context.RunId, from, card, title, ConfigValues.Text(context.Config["body"]) ?? string.Empty) { Item = context.Item ?? 0 };
    }

    // why no reference: one would let an earlier step's text choose whose branch goes out
    private static NodeId? StepOf(JsonObject config) =>
        ConfigValues.Text(config["from"]) is { } text && !ConfigValues.IsReference(text) && NodeId.TryFrom(text.Trim(), out var node) ? node : null;
}
