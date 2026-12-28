using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'pr_failed_checks' block (issue 6774, F7): the failed checks of a pull request's newest head, each with the few lines of its log that explain the failure.
/// Nothing failed, checks still running and a log that is gone are answers, not errors. It only reads. Check names and log lines are forge text: untrusted.
/// </summary>
/// <param name="pulls">Reads the pull request and its check logs.</param>
public sealed class PrFailedChecksBlock(IPullRequests pulls) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "pr_failed_checks";

    /// <summary>The most failed checks whose logs are read; 'more' counts the rest.</summary>
    private const int MaxChecks = 10;

    private const string NoLog = "no log: it is gone, or the check wrote none";

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal) { ["result"] = "object" });

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Failed checks of a PR";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Data;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([new("pull", BlockFieldType.Text, Caption: "Pull request")]);

    /// <inheritdoc />
    public string Example => """{"pull":"{{trigger.payload.pull}}"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return ConfigValues.Text(config["pull"]) is { Length: > 0 } ? [] : [("pull", "Name the pull request: owner/name#42 or its link")];
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (ConfigValues.Text(context.Config["pull"]) is not { Length: > 0 } pull)
        {
            return SindriErrors.GraphBlockFailed.With("pr_failed_checks needs a 'pull': owner/name#42 or the pull request's link");
        }

        var link = PrWaitBlock.LinkOf(pull);
        var read = await pulls.Get(link, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var report = await Report(read.Value, cancellationToken).ConfigureAwait(false);
        return report.IsError ? report.Error : new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal) { ["result"] = report.Value });
    }

    private async ValueTask<Result<JsonObject>> Report(PullView view, CancellationToken cancellationToken)
    {
        // why: a red run cancels the jobs it did not reach; they must not push the one that failed past the limit
        var failing = view.Checks.Failing.Distinct(StringComparer.Ordinal).Select(name => (Name: name, Conclusion: Conclusion(view.Checks, name)))
            .OrderBy(static c => string.Equals(c.Conclusion, "cancelled", StringComparison.Ordinal)).ToList();
        var failed = new JsonArray();
        foreach (var (check, conclusion) in failing.Take(MaxChecks))
        {
            var one = await One(view.Link, check, cancellationToken).ConfigureAwait(false);
            if (one.IsError)
            {
                return one.Error;
            }

            one.Value["conclusion"] = conclusion;
            failed.Add((JsonNode)one.Value);
        }

        // why: the logs are read by check name on whatever the head is by then, so a push meanwhile has to be said
        var again = failed.Count == 0 ? view : await pulls.Get(view.Link, cancellationToken).ConfigureAwait(false);
        return again.IsError
            ? again.Error
            : new JsonObject
            {
                ["pull"] = view.Link,
                ["head"] = view.HeadSha,
                ["moved"] = !string.Equals(again.Value.HeadSha, view.HeadSha, StringComparison.Ordinal),
                ["checks"] = view.Checks.State.ToString().ToLowerInvariant(),
                ["pending"] = view.Checks.Pending,
                ["more"] = Math.Max(0, failing.Count - MaxChecks),
                ["failed"] = failed,
            };
    }

    // why: several runs may share a name; the worst of them is the one that made it red
    private static string? Conclusion(PullChecks checks, string name)
    {
        var worst = (checks.Runs ?? []).Where(r => string.Equals(r.Name, name, StringComparison.Ordinal)).Select(static r => r.Conclusion).OrderBy(Rank).FirstOrDefault();
        return worst is not null && Rank(worst) < 2 ? worst : null;
    }

    private static int Rank(string conclusion) => conclusion switch { "failure" or "timed_out" or "action_required" => 0, "cancelled" => 1, _ => 2 };

    private async ValueTask<Result<JsonObject>> One(string link, string check, CancellationToken cancellationToken)
    {
        var log = await pulls.CheckLog(link, check, cancellationToken).ConfigureAwait(false);
        if (log.IsError)
        {
            return log.Error.Code == SindriErrors.ForgeNotFound.Code ? Check(check, string.Empty, cut: false, NoLog)
                : log.Error.Code == SindriErrors.ForgeRepoRefused.Code ? Check(check, string.Empty, cut: false, "the forge refuses to give this log to Sindri's token")
                : log.Error.Code == SindriErrors.ForgeUnavailable.Code ? Check(check, string.Empty, cut: false, "the log could not be read just now; call again")
                : log.Error;
        }

        var (lines, more, cut) = log.Value;
        var note = lines.Length == 0 ? NoLog
            : more > 0 ? string.Create(CultureInfo.InvariantCulture, $"{more} more failing lines are not shown; the check's log on the forge has them all")
            : null;
        return Check(check, lines, cut, note);
    }

    private static JsonObject Check(string check, string lines, bool cut, string? note) =>
        new() { ["check"] = check, ["lines"] = lines, ["cut"] = cut, ["note"] = note };
}
