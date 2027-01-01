using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'ask_owner' block: posts a question as a Needs-you row. The node leaves by 'answered' when someone answers ('answeredBy' is the caller's actor: 'human:&lt;client&gt;', 'session:launch:&lt;launch id&gt;' or 'session:&lt;client&gt;') and by 'timeout'
/// when its 'timeout' passes first, handing on the 'default' (empty text when there is none) as 'answer' and 'timeout' as 'answeredBy'. Without a 'timeout' it waits for an answer for ever, until its run is cancelled.
/// The workflow does the waiting; this block writes the question and holds the rules the workflow applies. With 'rerunOn' and 'rerunFrom' set, serve re-runs a run that ended from that step once the question was answered with that choice.
/// </summary>
/// <param name="questions">Where the question is written.</param>
/// <param name="clock">The clock.</param>
public sealed class AskOwnerBlock(IQuestionPort questions, TimeProvider clock) : IGraphBlock
{
    internal const string HumanOnlyField = "humanOnly";

    /// <summary>The block's name in a spec.</summary>
    public const string TypeName = "ask_owner";

    private static readonly BlockOutputs _outputs = new(
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["answer"] = "string",
            ["answeredBy"] = "string",
            ["note"] = "string",
            [HumanOnlyField] = "boolean",
        },
        ["answered", "timeout"]);

    // The fields that must hold one of the choices when there are any.
    private static readonly string[] _amongChoices = ["default", "recommended"];

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Ask owner";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("question", BlockFieldType.Text, Caption: "Question"),
        new("choices", BlockFieldType.TextList, Required: false, Caption: "Answers to offer"),
        new("freeText", BlockFieldType.Boolean, Required: false, Caption: "Also take a typed answer"),
        new(HumanOnlyField, BlockFieldType.Boolean, Required: false, Caption: "Only you may answer, no agent"),
        new("timeout", BlockFieldType.Text, Required: false, Caption: "Stop waiting after"),
        new("default", BlockFieldType.Text, Required: false, Caption: "Answer if nobody replies"),
        new("observed", BlockFieldType.Text, Required: false, Caption: "What was seen"),
        new("recommended", BlockFieldType.Text, Required: false, Caption: "Answer you recommend"),
        new("tradeoff", BlockFieldType.Text, Required: false, Caption: "What that answer costs"),
        new("action", BlockFieldType.Text, Required: false, Caption: "What the node does once answered"),
        new("proof", BlockFieldType.TextList, Required: false, Caption: "Links that back it up"),
        new("rerunOn", BlockFieldType.Text, Required: false, Caption: "Answer that starts a re-run"),
        new("rerunFrom", BlockFieldType.Text, Required: false, Caption: "Step the re-run starts from"),
    ]);

    /// <inheritdoc />
    public string Example => """{"question":"Ship the release?","choices":["yes","no"],"timeout":"2h","default":"no"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        if (Text(config["timeout"]) is { } timeout && !IsReference(timeout) && BlockDuration.Parse(timeout) is { IsError: true } bad)
        {
            problems.Add(("timeout", bad.Error.Message));
        }

        var choices = ChoicesOf(config);
        foreach (var field in _amongChoices)
        {
            if (Picked(config, field) is { } picked && !IsReference(picked) && choices.Count > 0 && !choices.Contains(picked, StringComparer.Ordinal))
            {
                problems.Add((field, $"must be one of the choices ({string.Join(", ", choices)}); change it"));
            }
        }

        problems.AddRange(HumanOnlyProblems(config));
        problems.AddRange(RerunProblems(config, choices));
        return problems;
    }

    // why a literal: a reference that resolves to nothing would open an owner-only question to agents
    private static IEnumerable<(string Field, string Problem)> HumanOnlyProblems(JsonObject config)
    {
        if (config[HumanOnlyField] is { } only && only.GetValueKind() is not (JsonValueKind.True or JsonValueKind.False))
        {
            yield return (HumanOnlyField, "must be true or false written out, not a reference");
        }
    }

    // why: a timeout never starts a re-run, so a 'rerunOn' equal to the 'default' would look as if it did
    private static IEnumerable<(string Field, string Problem)> RerunProblems(JsonObject config, IReadOnlyList<string> choices)
    {
        var (on, from) = (RerunOn(config), RerunFrom(config));
        if ((on is null) != (from is null))
        {
            yield return (on is null ? "rerunOn" : "rerunFrom", "is missing; set both 'rerunOn' and 'rerunFrom', or neither");
        }

        if (on is null)
        {
            yield break;
        }

        if (!choices.Contains(on, StringComparer.Ordinal))
        {
            yield return ("rerunOn", $"must be one of the choices ({string.Join(", ", choices)}); change it");
        }
        else if (string.Equals(on, Text(config["default"]), StringComparison.Ordinal))
        {
            yield return ("rerunOn", "must not be the 'default': a timeout never starts a re-run; change one of them");
        }
    }

    /// <summary>The answer after which the run is re-run.</summary>
    /// <param name="config">The node's config.</param>
    /// <returns>The node's 'rerunOn', or null when it sets none.</returns>
    public static string? RerunOn(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return Text(config["rerunOn"]);
    }

    /// <summary>The step that re-run starts from.</summary>
    /// <param name="config">The node's config.</param>
    /// <returns>The node's 'rerunFrom', or null when it sets none.</returns>
    public static string? RerunFrom(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return Text(config["rerunFrom"]);
    }

    /// <summary>How long the node waits for an answer.</summary>
    /// <param name="config">The node's config.</param>
    /// <returns>The wait, or null when the node waits for ever.</returns>
    public static TimeSpan? TimeoutOf(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return Text(config["timeout"]) is { } text && BlockDuration.Parse(text) is { IsSuccess: true } parsed ? parsed.Value : null;
    }

    /// <summary>The answers the node offers.</summary>
    /// <param name="config">The node's config.</param>
    /// <returns>The choices; empty when any text is an answer.</returns>
    public static IReadOnlyList<string> ChoicesOf(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return config["choices"] is JsonArray list ? [.. list.Select(Text).OfType<string>()] : [];
    }

    /// <summary>Whether a question with choices also takes a typed answer.</summary>
    /// <param name="config">The node's config.</param>
    /// <returns>True when the node's 'freeText' is true.</returns>
    public static bool FreeTextOf(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return config["freeText"] is JsonValue v && v.GetValueKind() == JsonValueKind.True;
    }

    /// <summary>Whether only the owner at this computer may answer.</summary>
    /// <param name="config">The node's config.</param>
    /// <returns>True when 'humanOnly' is the literal true.</returns>
    public static bool HumanOnlyOf(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return config[HumanOnlyField] is JsonValue v && v.GetValueKind() == JsonValueKind.True;
    }

    /// <summary>Checks an answer against the choices.</summary>
    /// <param name="choices">The choices the node offers.</param>
    /// <param name="text">A free-text answer, or null.</param>
    /// <param name="choice">A picked choice, or null.</param>
    /// <param name="freeText">True when the question takes a text that is none of its choices.</param>
    /// <returns>What is wrong with the answer, or null when it is acceptable.</returns>
    public static string? CheckAnswer(IReadOnlyList<string> choices, string? text, string? choice, bool freeText)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var hasText = !string.IsNullOrWhiteSpace(text);
        var hasChoice = !string.IsNullOrWhiteSpace(choice);
        if (hasText == hasChoice)
        {
            return hasText ? "an answer is only one of a text and a choice" : "the question needs an answer: a text or a choice";
        }

        if (hasChoice && choices.Count == 0)
        {
            return "this question has no choices; answer with a text";
        }

        return hasText && freeText ? null : NotAChoice(choices, (hasChoice ? choice : text) ?? string.Empty);
    }

    private static string? NotAChoice(IReadOnlyList<string> choices, string given) =>
        choices.Count > 0 && !choices.Contains(given, StringComparer.Ordinal) ? $"'{given}' is not one of the choices ({string.Join(", ", choices)})" : null;

    /// <summary>What the node hands on once it is answered or has timed out.</summary>
    /// <param name="config">The node's config.</param>
    /// <param name="answer">The answer, or null when the timeout passed with none.</param>
    /// <param name="answeredBy">Who answered (the caller's actor: 'human:&lt;client&gt;', 'session:launch:&lt;launch id&gt;' or 'session:&lt;client&gt;'); ignored when <paramref name="answer"/> is null (the timeout branch).</param>
    /// <param name="note">The note sent with the answer, or null. The 'note' output is empty text without one, and always at the timeout.</param>
    /// <returns>The outputs and the branch taken.</returns>
    public static AskOwnerOutcome Resolve(JsonObject config, string? answer, string answeredBy, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        var outcome = answer is null
            ? new AskOwnerOutcome(new JsonObject { ["answer"] = Text(config["default"]) ?? string.Empty, ["answeredBy"] = "timeout", ["note"] = string.Empty }, "timeout")
            : new AskOwnerOutcome(new JsonObject { ["answer"] = answer, ["answeredBy"] = answeredBy, ["note"] = note ?? string.Empty }, "answered");

        // why only when set: the output of every other question stays as the runs in flight recorded it
        if (HumanOnlyOf(config))
        {
            outcome.Outputs[HumanOnlyField] = true;
        }

        return outcome;
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var question = Text(context.Config["question"]);
        if (string.IsNullOrWhiteSpace(question))
        {
            return SindriErrors.GraphBlockFailed.With("ask_owner needs a non-empty 'question'");
        }

        if (Text(context.Config["timeout"]) is { } timeoutText && BlockDuration.Parse(timeoutText) is { IsError: true } bad)
        {
            return bad.Error;
        }

        // why: a 'default' or 'recommended' written as a reference had no value when the config was checked
        var choices = ChoicesOf(context.Config);
        if (choices.Count > 0 && _amongChoices.FirstOrDefault(f => Picked(context.Config, f) is { } picked && !choices.Contains(picked, StringComparer.Ordinal)) is { } field)
        {
            return SindriErrors.GraphBlockFailed.With($"'{field}' is '{Text(context.Config[field])}', which is not one of the choices ({string.Join(", ", choices)}); change it");
        }

        var timeoutAt = TimeoutOf(context.Config) is { } wait ? clock.GetUtcNow() + wait : (DateTimeOffset?)null;
        var ask = new QuestionAsk(context.RunId, context.Node, question, choices, Text(context.Config["default"]), timeoutAt)
        {
            FreeText = FreeTextOf(context.Config),
            HumanOnly = HumanOnlyOf(context.Config),
            Item = context.Item,
            BatchWorkflow = context.BatchWorkflow,
            Observed = Filled(context.Config["observed"]),
            Recommended = Filled(context.Config["recommended"]),
            Tradeoff = Filled(context.Config["tradeoff"]),
            Action = Filled(context.Config["action"]),
            Proof = ProofOf(context.Config),
        };
        var posted = await questions.Post(ask, cancellationToken).ConfigureAwait(false);
        return posted.IsError ? posted.Error : new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal));
    }

    // why: a reference that resolved to nothing leaves empty text, which is no observation, recommendation or tradeoff
    private static string? Filled(JsonNode? node) => Text(node) is { } text && !string.IsNullOrWhiteSpace(text) ? text : null;

    // why: an empty 'default' is a wrong default, as it always was; an empty recommendation is none
    private static string? Picked(JsonObject config, string field) => string.Equals(field, "recommended", StringComparison.Ordinal) ? Filled(config[field]) : Text(config[field]);

    private static List<string>? ProofOf(JsonObject config) =>
        config["proof"] is JsonArray list && list.Select(Filled).OfType<string>().ToList() is { Count: > 0 } proof ? proof : null;

    private static bool IsReference(string text) => text.Contains("{{", StringComparison.Ordinal);

    private static string? Text(JsonNode? node) => node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
}
