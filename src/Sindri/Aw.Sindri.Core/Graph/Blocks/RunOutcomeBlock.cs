using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'run_outcome' block: says how the run ended, beside its status ('done', 'stopped', 'nothing' or 'needs_skill', and one sentence). It changes no status: a failed run stays failed.
/// When a run reaches two of them, the last one that ran counts. <see cref="RunOutcomes"/> reads it back.
/// </summary>
public sealed class RunOutcomeBlock : IGraphBlock
{
    private const string Person = "person";
    private const string Session = "session";
    private const string Workflow = "workflow";

    private static readonly string[] _kinds = ["done", "stopped", "nothing", "needs_skill"];

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal) { ["kind"] = "string", ["text"] = "string", ["by"] = "string" });

    /// <inheritdoc />
    public string Type => "run_outcome";

    /// <inheritdoc />
    public string Title => "Record how the run ended";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("kind", BlockFieldType.Text, Caption: "How it ended", Choices:
        [
            new("done", "Done"), new("stopped", "Stopped"), new("nothing", "Nothing to do"), new("needs_skill", "Needs the column's skill"),
        ]),
        new("text", BlockFieldType.Text, Caption: "In one sentence"),
        new("by", BlockFieldType.Text, Required: false, Caption: "Who decided"),
    ]);

    /// <inheritdoc />
    public string Example => """{"kind":"stopped","text":"Stopped at Review the plan. Nothing was built.","by":"{{ask.answeredBy}}"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return Text(config["kind"]) is { } kind && !_kinds.Contains(kind, StringComparer.Ordinal)
            ? [("kind", $"must be one of {string.Join(", ", _kinds)}; change it")]
            : [];
    }

    /// <inheritdoc />
    public ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var kind = Text(context.Config["kind"]);
        if (kind is null || !_kinds.Contains(kind, StringComparer.Ordinal))
        {
            return Failed($"run_outcome needs a 'kind' of {string.Join(", ", _kinds)}");
        }

        var text = Text(context.Config["text"]);
        if (string.IsNullOrWhiteSpace(text))
        {
            return Failed("run_outcome needs a non-empty 'text'");
        }

        // why: the engine redacts a block's outputs before it stores them, so the sentence needs no scrub here
        return ValueTask.FromResult<Result<BlockResult>>(new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["kind"] = JsonValue.Create(kind),
            ["text"] = JsonValue.Create(text),
            ["by"] = JsonValue.Create(By(Text(context.Config["by"]))),
        }));
    }

    // why: an answer's 'answeredBy' is an actor with a client or launch id; only which sort of caller it was leaves the run
    private static string By(string? actor) =>
        actor is null ? Workflow
        : string.Equals(actor, Person, StringComparison.Ordinal) || OwnerApproval.ActorPrefixes.Any(p => actor.StartsWith(p, StringComparison.Ordinal)) ? Person
        : string.Equals(actor, Session, StringComparison.Ordinal) || actor.StartsWith("session:", StringComparison.Ordinal) ? Session
        : Workflow;

    private static ValueTask<Result<BlockResult>> Failed(string message) => ValueTask.FromResult<Result<BlockResult>>(SindriErrors.GraphBlockFailed.With(message));

    private static string? Text(JsonNode? node) => node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
}
