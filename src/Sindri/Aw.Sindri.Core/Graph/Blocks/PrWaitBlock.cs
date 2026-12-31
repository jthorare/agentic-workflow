using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'pr_wait' block (#5511 PR 1): waits until a pull request's checks finish, it merges, or it needs attention, without a bash 'sleep' loop. The block reads the pull request and its threads once through
/// <see cref="IPullRequests"/> and says whether the wait is over. When it is not, the workflow parks on a Temporal timer for 'intervalSeconds' and runs the block again, until 'timeoutSeconds'
/// passes; the run costs nothing while it sleeps and a cancel ends the wait. The reads are plain forge GETs, so a test run makes them for real.
/// </summary>
/// <param name="pulls">Reads the pull request.</param>
public sealed class PrWaitBlock(IPullRequests pulls) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "pr_wait";

    /// <summary>The default seconds between two reads.</summary>
    public const int DefaultIntervalSeconds = 60;

    /// <summary>The fewest seconds between two reads.</summary>
    public const int MinIntervalSeconds = 30;

    /// <summary>The most seconds between two reads.</summary>
    public const int MaxIntervalSeconds = 600;

    /// <summary>The default timeout: one hour.</summary>
    public const int DefaultTimeoutSeconds = 3600;

    /// <summary>The longest timeout: 12 hours; with the stretched interval that is about 150 reads, so the run's history stays small.</summary>
    public const int MaxTimeoutSeconds = 43200;

    private static readonly BlockChoice[] _untilChoices =
    [
        new(PrWaitCondition.ChecksDone, "Checks finish (pass or fail)"),
        new(PrWaitCondition.ChecksPass, "Checks pass"),
        new(PrWaitCondition.Merged, "It merges"),
        new(PrWaitCondition.Closed, "It closes or merges"),
        new(PrWaitCondition.Attention, "It needs attention"),
    ];

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["met"] = "boolean",
        ["timedOut"] = "boolean",
        ["reason"] = "string",
        ["state"] = "string",
        ["checks"] = "string",
        ["failing"] = "array",
        ["reviewDecision"] = "string",
        ["unresolvedThreads"] = "number",
        ["headSha"] = "string",
    });

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Wait for a PR";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Logic;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("pr", BlockFieldType.Text, Caption: "Pull request"),
        new("until", BlockFieldType.Text, Required: false, Caption: "Wait until", Choices: _untilChoices),
        new("timeoutSeconds", BlockFieldType.Number, Required: false, Caption: "Give up after (seconds)"),
        new("intervalSeconds", BlockFieldType.Number, Required: false, Caption: "Check every (seconds)", Advanced: true),
    ]);

    /// <inheritdoc />
    public string Example => """{"pr":"{{trigger.payload.pr}}","until":"checks_done","timeoutSeconds":3600}""";

    /// <summary>Reads 'until' from a config; 'checks_done' when it is missing.</summary>
    /// <param name="config">The node's config.</param>
    /// <returns>The condition.</returns>
    public static string UntilOf(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return ConfigValues.Text(config["until"]) is { Length: > 0 } until ? until : PrWaitCondition.ChecksDone;
    }

    /// <summary>Reads how long the workflow waits before it gives up.</summary>
    /// <param name="config">The node's config.</param>
    /// <returns>The timeout, from the config or the default, never past <see cref="MaxTimeoutSeconds"/>.</returns>
    public static TimeSpan TimeoutOf(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return TimeSpan.FromSeconds(Math.Clamp(ConfigValues.Int(config["timeoutSeconds"]) ?? DefaultTimeoutSeconds, 1, MaxTimeoutSeconds));
    }

    /// <summary>Reads how long the workflow sleeps between two reads. A long timeout stretches it (at most about 150 reads), which keeps the run's history small.</summary>
    /// <param name="config">The node's config.</param>
    /// <returns>The interval, clamped to the allowed range.</returns>
    public static TimeSpan IntervalOf(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var asked = Math.Clamp(ConfigValues.Int(config["intervalSeconds"]) ?? DefaultIntervalSeconds, MinIntervalSeconds, MaxIntervalSeconds);
        return TimeSpan.FromSeconds(Math.Max(asked, TimeoutOf(config).TotalSeconds / 150));
    }

    /// <summary>Turns the config's 'pr' into the link the forge port reads: 'owner/name#42' becomes a github.com pull URL, any other text passes as it is.</summary>
    /// <param name="text">The 'pr' value.</param>
    /// <returns>The link.</returns>
    public static string LinkOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.Trim();
        return BoardPr.TryParse(trimmed, out var repo, out var number) ? string.Create(CultureInfo.InvariantCulture, $"https://github.com/{repo}/pull/{number}") : trimmed;
    }

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        if (ConfigValues.Text(config["pr"]) is not { Length: > 0 })
        {
            problems.Add(("pr", "Name the pull request: owner/name#42 or its link"));
        }

        if (Literal(config, "until") is { } until && !PrWaitCondition.All.Contains(until, StringComparer.Ordinal))
        {
            problems.Add(("until", $"Use one of {string.Join(", ", PrWaitCondition.All)}"));
        }

        AddRange(problems, config, "timeoutSeconds", 1, MaxTimeoutSeconds);
        AddRange(problems, config, "intervalSeconds", MinIntervalSeconds, MaxIntervalSeconds);
        return problems;
    }

    // why: a '{{ref}}' value is only known when the run reads it, so only a literal can be checked now
    private static string? Literal(JsonObject config, string field) =>
        config[field] is { } node && ConfigValues.Text(node) is { } text && !ConfigValues.IsReference(text) ? text : null;

    private static void AddRange(List<(string Field, string Problem)> problems, JsonObject config, string field, int least, int most)
    {
        if (Literal(config, field) is null)
        {
            return;
        }

        if (ConfigValues.Int(config[field]) is not { } number || number < least || number > most)
        {
            problems.Add((field, string.Create(CultureInfo.InvariantCulture, $"Use a whole number of seconds from {least} to {most}")));
        }
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var until = UntilOf(context.Config);
        if (!PrWaitCondition.All.Contains(until, StringComparer.Ordinal))
        {
            return SindriErrors.GraphBlockFailed.With($"pr_wait 'until' is '{until}'; use one of {string.Join(", ", PrWaitCondition.All)}");
        }

        if (ConfigValues.Text(context.Config["pr"]) is not { Length: > 0 } pr)
        {
            return SindriErrors.GraphBlockFailed.With("pr_wait needs a 'pr': owner/name#42 or the pull request's link");
        }

        var read = await PrWaitReport.Read(pulls, LinkOf(pr), until, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        return new BlockResult(read.Value.ToOutputs());
    }
}
