using System.Text.Json.Nodes;
using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'triage_answer' block (Boards PR 7, REQ-11): answers a low-risk question of the owner's inbox from the owner's standing instructions, or holds it. It leaves by 'answered' or by 'held'. A high-risk
/// question (a push, merge, deploy, delete or extra usage) is always held. The port refuses a run that is not the owner-activated 'inbox-triage' workflow, so no other workflow can answer with it.
/// </summary>
/// <param name="triage">Answers or holds the question.</param>
public sealed class TriageAnswerBlock(ITriageAnswerPort triage) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "triage_answer";

    private static readonly BlockOutputs _outputs = new(
        new Dictionary<string, string>(StringComparer.Ordinal) { ["risk"] = "string", ["answer"] = "string?" },
        ["answered", "held"]);

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Answer for the owner";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("key", BlockFieldType.Text, Caption: "Question key"),
        new("choice", BlockFieldType.Text, Required: false, Caption: "Choice to answer with"),
        new("text", BlockFieldType.Text, Required: false, Caption: "Text to answer with"),
    ]);

    /// <inheritdoc />
    public string Example => """{"key":"{{trigger.payload.key}}","choice":"{{decide.choice}}"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return ConfigValues.Text(config["choice"]) is { Length: > 0 } && ConfigValues.Text(config["text"]) is { Length: > 0 }
            ? [("text", "give a choice or a text, not both")]
            : [];
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (ConfigValues.Text(context.Config["key"])?.Trim() is not { Length: > 0 } key)
        {
            return SindriErrors.GraphBlockFailed.With("triage_answer needs the question's 'key'");
        }

        var choice = ConfigValues.Text(context.Config["choice"])?.Trim() is { Length: > 0 } c ? c : null;
        var text = ConfigValues.Text(context.Config["text"])?.Trim() is { Length: > 0 } t ? t : null;
        var done = await triage.Answer(context.RunId, new TriageAnswerAsk(key, text, choice), cancellationToken).ConfigureAwait(false);
        if (done.IsError)
        {
            return done.Error;
        }

        var held = done.Value.Outcome == TriageOutcome.Held;
        return new BlockResult(
            new Dictionary<string, JsonNode?>(StringComparer.Ordinal) { ["risk"] = done.Value.Risk.ToString().ToLowerInvariant(), ["answer"] = done.Value.Answer },
            [held ? "held" : "answered"]);
    }
}
