using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Outcomes;

/// <summary>
/// The cohort contract of outcome metrics (issue 5262): how eligible units are counted, whatever was retried and whatever evidence is
/// missing. Pure: it reads no clock, no store and no profile.
/// </summary>
public static class OutcomeCohort
{
    /// <summary>The version of the <see cref="OutcomeResult"/> payload this build writes and reads.</summary>
    public const int Contract = 1;

    /// <summary>Counts <paramref name="metric"/> over <paramref name="observations"/> within <paramref name="bounds"/>.</summary>
    /// <param name="metric">The definition.</param>
    /// <param name="bounds">The window and the cutoff.</param>
    /// <param name="observations">The observations that were read, in any order. Those above the cutoff or bound to another definition are not counted.</param>
    /// <param name="missing">Why events up to the cutoff were not all read; empty when they all were.</param>
    /// <returns>The result, or SND-OBS-005 when the definition or the bounds can't be counted.</returns>
    public static Result<OutcomeResult> Count(
        OutcomeMetric metric,
        OutcomeBounds bounds,
        IReadOnlyList<OutcomeObservation> observations,
        IReadOnlyList<OutcomeMissing> missing)
    {
        ArgumentNullException.ThrowIfNull(metric);
        ArgumentNullException.ThrowIfNull(bounds);
        ArgumentNullException.ThrowIfNull(observations);
        ArgumentNullException.ThrowIfNull(missing);

        if ((MetricProblem(metric) ?? BoundsProblem(bounds)) is { } problem)
        {
            return SindriErrors.OutcomeDefinitionInvalid.With(problem);
        }

        var counts = CountUnits(metric, bounds, observations);
        var confirmed = counts.Success + counts.Failure;
        var numerator = metric.Numerator == OutcomeEvidence.Success ? counts.Success : counts.Failure;
        var complete = missing.Count == 0;
        return new OutcomeResult(
            Contract,
            metric.Name,
            metric.Version,
            metric.Cohort,
            metric.PolicyRevision,
            bounds,
            counts,
            complete && confirmed >= metric.MinimumSample ? RateOf(numerator, confirmed) : null,
            complete ? RateOf(confirmed, counts.Eligible) : null,
            [.. missing.Distinct().Order()]);
    }

    /// <summary>Reads a result payload and refuses one this build's contract version does not cover.</summary>
    /// <param name="utf8Json">The payload.</param>
    /// <param name="options">The package's AwJson options.</param>
    /// <returns>The result, AW-KERNEL-001 when the payload is not a result, or SND-OBS-004 when its contract version is not <see cref="Contract"/>.</returns>
    public static Result<OutcomeResult> Read(ReadOnlySpan<byte> utf8Json, JsonSerializerOptions options) =>
        // The version is read first: a later version may have another shape, and then the typed read would blame the shape.
        ContractOf(utf8Json) is { } contract && contract != Contract
            ? SindriErrors.OutcomeContractUnsupported.With(string.Create(CultureInfo.InvariantCulture, $"The outcome result has contract version {contract}; this build reads version {Contract}."))
            : AwJson.Deserialize<OutcomeResult>(utf8Json, options);

    private static OutcomeCounts CountUnits(OutcomeMetric metric, OutcomeBounds bounds, IReadOnlyList<OutcomeObservation> observations)
    {
        var total = new OutcomeCounts(0, 0, 0, 0, 0, 0, 0, 0);
        var sessions = new HashSet<SessionId>();
        var units = observations
            .Where(o => o.Sequence <= bounds.Cutoff && IsBoundTo(metric, o))
            .OrderBy(static o => o.Sequence)
            .ThenBy(static o => o.Evidence)
            .GroupBy(static o => o.Unit);

        foreach (var unit in units)
        {
            // The first enrollment places the unit. A later one is a repeated delivery and never moves it to another window.
            var enrolled = unit.FirstOrDefault(static o => o.Evidence == OutcomeEvidence.Enrolled);
            if (enrolled is null || !IsInWindow(bounds, enrolled.At))
            {
                continue;
            }

            if (IsExcluded(metric, enrolled))
            {
                total = total with { Excluded = total.Excluded + 1 };
                continue;
            }

            var pending = bounds.CutoffAt - enrolled.At < metric.Horizon;
            var outcome = unit.LastOrDefault(static o => IsOutcome(o.Evidence))?.Evidence;
            total = AddOutcome(total, outcome, pending) with
            {
                Eligible = total.Eligible + 1,
                Attempts = total.Attempts + unit.Where(static o => o.Evidence == OutcomeEvidence.Attempt).DistinctBy(static o => o.Attempt).Count(),
            };
            sessions.UnionWith(unit.Select(static o => o.Session).OfType<SessionId>());
        }

        return total with { Sessions = sessions.Count };
    }

    private static bool IsBoundTo(OutcomeMetric metric, OutcomeObservation observation) =>
        observation.MetricVersion == metric.Version && string.Equals(observation.Metric, metric.Name, StringComparison.Ordinal);

    private static bool IsInWindow(OutcomeBounds bounds, DateTimeOffset at) => at >= bounds.From && at < bounds.To;

    private static bool IsExcluded(OutcomeMetric metric, OutcomeObservation enrolled) =>
        (enrolled.Labels ?? []).Any(label => metric.Exclusions.Contains(label, StringComparer.Ordinal));

    private static bool IsOutcome(OutcomeEvidence evidence) => evidence is OutcomeEvidence.Success or OutcomeEvidence.Failure;

    private static OutcomeCounts AddOutcome(OutcomeCounts total, OutcomeEvidence? outcome, bool pending)
    {
        if (outcome == OutcomeEvidence.Success)
        {
            return total with { Success = total.Success + 1 };
        }

        if (outcome == OutcomeEvidence.Failure)
        {
            return total with { Failure = total.Failure + 1 };
        }

        return pending ? total with { Pending = total.Pending + 1 } : total with { Unknown = total.Unknown + 1 };
    }

    private static OutcomeRate? RateOf(int numerator, int denominator) => denominator == 0 ? null : new OutcomeRate(numerator, denominator);

    private static string? MetricProblem(OutcomeMetric metric) => metric switch
    {
        _ when !IsOutcome(metric.Numerator) => "The numerator must be success or failure.",
        { Version: < 1 } => "The definition's version must be 1 or more.",
        { MinimumSample: < 0 } => "The minimum sample must be 0 or more.",
        _ when metric.Horizon <= TimeSpan.Zero => "The horizon must be above zero.",
        _ => null,
    };

    private static string? BoundsProblem(OutcomeBounds bounds)
    {
        if (bounds.From.Offset != TimeSpan.Zero || bounds.To.Offset != TimeSpan.Zero || bounds.CutoffAt.Offset != TimeSpan.Zero)
        {
            return "The window and the cutoff time must be UTC.";
        }

        if (bounds.To <= bounds.From)
        {
            return "The window must end after it starts.";
        }

        return bounds.Cutoff < 0 ? "The cutoff sequence must be 0 or more." : null;
    }

    // Null when the payload has no readable version; the typed read then says what is wrong with it.
    private static int? ContractOf(ReadOnlySpan<byte> utf8Json)
    {
        try
        {
            var reader = new Utf8JsonReader(utf8Json);
            var root = JsonElement.ParseValue(ref reader);
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("contract", out var contract)
                && contract.ValueKind == JsonValueKind.Number
                && contract.TryGetInt32(out var version)
                ? version
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
