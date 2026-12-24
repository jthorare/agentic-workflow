using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'schedule_once' block: parks the run on one durable timer, then goes on. 'delay' is a length from now ('+10m', '+3h', '90s') and 'at' is one UTC time ('2026-12-20T09:00:00Z'); write exactly one.
/// Like 'wait', the block does the sum and the workflow sleeps on a Temporal timer for the 'waitedSeconds' it hands on, so a restart or a deploy never loses the timer and a cancel ends it.
/// A 'delay' of nothing or less, or an 'at' that has passed, fails the node: a timer in the past would fire at once and hide a mistake.
/// </summary>
/// <param name="clock">The clock.</param>
public sealed class ScheduleOnceBlock(TimeProvider clock) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "schedule_once";

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal) { ["timerId"] = "string", ["fireAt"] = "string", ["waitedSeconds"] = "number", ["label"] = "string" });

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Schedule once";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Logic;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("delay", BlockFieldType.Text, Required: false, Caption: "Continue after"),
        new("at", BlockFieldType.Text, Required: false, Caption: "Continue at (UTC)"),
        new("label", BlockFieldType.Text, Required: false, Caption: "What the timer is for"),
    ], OneOf: [["delay", "at"]]);

    /// <inheritdoc />
    public string Example => """{"delay":"+10m","label":"post-deploy check"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        foreach (var (field, problem) in WaitSchedule.Check(AsWait(config)))
        {
            problems.Add((field switch { "duration" => "delay", "until" => "at", _ => field }, problem));
        }

        if (ConfigValues.Text(config["at"]) is { } at && !ConfigValues.IsReference(at) && !IsUtcInstant(at))
        {
            problems.Add(("at", $"'{at}' has no zone; write a UTC time such as 2026-12-20T09:00:00Z"));
        }

        return problems;
    }

    /// <inheritdoc />
    public ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var now = clock.GetUtcNow();
        if (ConfigValues.Text(context.Config["at"]) is { } at && !IsUtcInstant(at))
        {
            return Done(SindriErrors.GraphBlockFailed.With($"schedule_once's 'at' is '{at}', which has no zone; write a UTC time such as 2026-12-20T09:00:00Z"));
        }

        var wake = WaitSchedule.WakeAt(AsWait(context.Config), now);
        if (wake.IsError)
        {
            return Done(wake.Error);
        }

        if (wake.Value <= now)
        {
            return Done(SindriErrors.GraphBlockFailed.With($"schedule_once's time {wake.Value:O} has passed; write a later 'at'"));
        }

        var label = ConfigValues.Text(context.Config["label"]) ?? string.Empty;
        return Done(new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["timerId"] = TimerId(context),
            ["fireAt"] = wake.Value.ToString("O", CultureInfo.InvariantCulture),
            ["waitedSeconds"] = Math.Round((wake.Value - now).TotalSeconds, 3, MidpointRounding.AwayFromZero),
            ["label"] = label,
        }));
    }

    // why: the same run, node and loop item always get the same timer id, so a replay names the same timer
    private static string TimerId(BlockContext context)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"{context.RunId}|{context.Node}|{context.Item}");
        return "tmr_" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..20];
    }

    // 'delay' reads as a wait 'duration' with the plus sign of '+10m' dropped; 'at' as an 'until'
    private static JsonObject AsWait(JsonObject config)
    {
        var wait = new JsonObject();
        if (ConfigValues.Text(config["delay"]) is { } delay)
        {
            wait["duration"] = delay.Trim().TrimStart('+');
        }

        if (ConfigValues.Text(config["at"]) is { } at)
        {
            wait["until"] = at;
        }

        return wait;
    }

    private static bool IsUtcInstant(string text) =>
        text.EndsWith('Z') || (text.Length > 6 && text[^6] is '+' or '-' && text[^3] == ':');

    private static ValueTask<Result<BlockResult>> Done(Result<BlockResult> result) => ValueTask.FromResult(result);
}
