using System.Text.Json.Nodes;
using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'command_gate' block: runs one command, with no shell, at most once. The workflow runs the block with a single activity attempt, so a worker crash never repeats a mutating command.
/// 'risk' is a literal word: 'low' runs straight away, anything else is 'high' and needs a person's yes first. A high-risk command runs only when 'approvalNode' names an upstream 'ask_owner' node
/// whose 'answeredBy' starts with 'human:' and whose 'answer' is 'approveChoice' (default 'approve'); an agent session's answer never counts. Without that the node leaves by 'refused' and runs nothing.
/// It leaves by 'succeeded' on exit code 0 and 'failed' on any other end, a timeout included. A test run records "would have run" and starts no process (<see cref="GraphFence.CommandGate"/>).
/// </summary>
/// <param name="commands">Where the command runs.</param>
public sealed class CommandGateBlock(ICommandGatePort commands) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "command_gate";

    private const string DefaultApproval = "approve";

    // why: these roots read what a webhook or caller sent, so their 'answeredBy' is not a person's answer
    private static readonly string[] _notAnswers = ["trigger", "item", "workflow"];

    private static readonly TimeSpan _defaultTimeout = TimeSpan.FromMinutes(30);

    // why: the block activity may run an hour (GraphActivityOptions.Block); a command past this is killed by its own timeout, not by the activity
    private static readonly TimeSpan _longest = TimeSpan.FromMinutes(55);

    private static readonly BlockOutputs _outputs = new(
        new Dictionary<string, string>(StringComparer.Ordinal) { ["executed"] = "boolean", ["exitCode"] = "number", ["stdout"] = "string", ["stderr"] = "string", ["reason"] = "string" },
        ["succeeded", "failed", "refused"]);

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Run a command once";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("command", BlockFieldType.TextList, Caption: "Program and arguments"),
        new("cwd", BlockFieldType.Text, Caption: "Folder"),
        new("risk", BlockFieldType.Text, Caption: "Risk", Choices: [new("low", "Low: runs at once"), new("high", "High: needs your yes first")]),
        new("approvalNode", BlockFieldType.Text, Required: false, Caption: "The ask_owner step that asked"),
        new("approveChoice", BlockFieldType.Text, Required: false, Caption: "Answer that approves", Advanced: true),
        new("timeout", BlockFieldType.Text, Required: false, Caption: "Stop it after", Advanced: true),
    ]);

    /// <inheritdoc />
    public string Example => """{"command":["terraform","apply","tfplan"],"cwd":"/work/infra","risk":"high","approvalNode":"approve"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        CheckRisk(config, problems);
        if (ConfigValues.Text(config["timeout"]) is { } timeout && !ConfigValues.IsReference(timeout) && BlockDuration.Parse(timeout) is { IsError: true } bad)
        {
            problems.Add(("timeout", bad.Error.Message));
        }

        if (config["command"] is JsonArray { Count: 0 })
        {
            problems.Add(("command", "needs a program as its first item"));
        }

        return problems;
    }

    private static void CheckRisk(JsonObject config, List<(string Field, string Problem)> problems)
    {
        var risk = ConfigValues.Text(config["risk"]);
        if (risk is not null && (ConfigValues.IsReference(risk) || risk is not ("low" or "high")))
        {
            problems.Add(("risk", $"is '{risk}'; write the literal word low or high (a reference can't be checked before the run)"));
        }

        var node = Node(config);
        if (risk is not null && !string.Equals(risk, "low", StringComparison.Ordinal) && node is null)
        {
            problems.Add(("approvalNode", "a high-risk command needs 'approvalNode': the id of the ask_owner step that asks for your yes"));
        }

        if (node is not null && (ConfigValues.IsReference(node) || _notAnswers.Contains(node)))
        {
            problems.Add(("approvalNode", "must be the id of an ask_owner step written out, not a reference or 'trigger', 'item' or 'workflow'"));
        }
    }

    /// <summary>Whether the node's raw config runs without anyone's yes: only a literal 'low' risk does.</summary>
    /// <param name="config">The node's config as written.</param>
    /// <returns>True for a literal low risk.</returns>
    public static bool IsLowRisk(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return string.Equals(config["risk"] is JsonValue v && v.TryGetValue<string>(out var text) ? text : null, "low", StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var ask = Read(context);
        if (ask.IsError)
        {
            return ask.Error;
        }

        // why: the written config decides the risk, so a reference can't turn a high-risk command low; 'high' is every word but a literal 'low'
        if (!IsLowRisk(context.RawConfig) && Refusal(context) is { } reason)
        {
            return Leave("refused", Outputs(executed: false, -1, string.Empty, string.Empty, reason));
        }

        var run = await commands.Run(ask.Value, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        var ended = run.Value;
        var why = ended.TimedOut ? $"the command ran longer than {ask.Value.Timeout} and was stopped" : ended.ExitCode == 0 ? string.Empty : $"the command exited with code {ended.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        return Leave(ended.ExitCode == 0 && !ended.TimedOut ? "succeeded" : "failed", Outputs(executed: true, ended.ExitCode, ended.Stdout, ended.Stderr, why));
    }

    private static Result<CommandGateAsk> Read(BlockContext context)
    {
        var argv = context.Config["command"] is JsonArray list ? list.Select(static i => ConfigValues.Text(i)).OfType<string>().ToList() : [];
        if (argv.Count == 0 || string.IsNullOrWhiteSpace(argv[0]))
        {
            return SindriErrors.GraphBlockFailed.With("command_gate needs a 'command' list whose first item is the program");
        }

        if (ConfigValues.Text(context.Config["cwd"])?.Trim() is not { Length: > 0 } cwd)
        {
            return SindriErrors.GraphBlockFailed.With("command_gate needs a 'cwd': the folder the command runs in");
        }

        var timeout = Timeout(context.Config);
        return timeout.IsError ? timeout.Error : new CommandGateAsk(argv, cwd, timeout.Value);
    }

    private static Result<TimeSpan> Timeout(JsonObject config)
    {
        if (ConfigValues.Text(config["timeout"]) is not { } text)
        {
            return _defaultTimeout;
        }

        var parsed = BlockDuration.Parse(text);
        return parsed.IsError ? parsed.Error : parsed.Value > _longest ? _longest : parsed.Value;
    }

    // The reason a high-risk command may not run, or null when a person approved it. A test run's ask_owner answers as 'test' (GraphTestWalk), which counts only there.
    private static string? Refusal(BlockContext context)
    {
        var node = Node(context.RawConfig);
        if (context.Item is not null)
        {
            return "a high-risk command inside a for_each can't be approved by one answer; run it outside the loop";
        }

        if (node is null || _notAnswers.Contains(node))
        {
            return "a high-risk command needs 'approvalNode', the ask_owner step that asks for your yes";
        }

        var by = ConfigValues.Text(context.Resolve($"{node}.answeredBy"));
        var answer = ConfigValues.Text(context.Resolve($"{node}.answer"));
        var approve = ConfigValues.Text(context.Config["approveChoice"]) is { Length: > 0 } chosen ? chosen : DefaultApproval;
        return by is null || answer is null
            ? $"'{node}' has not answered; the command needs your yes from an ask_owner step that ran before it"
            : AnswerRefusal(node, by, answer, approve);
    }

    private static string? AnswerRefusal(string node, string by, string answer, string approve)
    {
        var human = by.StartsWith("human:", StringComparison.Ordinal) || by.StartsWith("session:", StringComparison.Ordinal) || (GraphTestRecorder.Active && string.Equals(by, "test", StringComparison.Ordinal));
        if (!human)
        {
            return $"'{node}' was answered by '{by}'; only a person ('human:...') or an agent session ('session:...') can approve a high-risk command";
        }

        return string.Equals(answer, approve, StringComparison.Ordinal) ? null : $"'{node}' answered '{answer}', not '{approve}', so the command did not run";
    }

    private static string? Node(JsonObject config) => ConfigValues.Text(config["approvalNode"])?.Trim() is { Length: > 0 } text ? text : null;

    private static Dictionary<string, JsonNode?> Outputs(bool executed, int exitCode, string stdout, string stderr, string reason) => new(StringComparer.Ordinal)
    {
        ["executed"] = executed,
        ["exitCode"] = exitCode,
        ["stdout"] = stdout,
        ["stderr"] = stderr,
        ["reason"] = reason,
    };

    private static BlockResult Leave(string branch, Dictionary<string, JsonNode?> outputs) => new(outputs, [branch]);
}
