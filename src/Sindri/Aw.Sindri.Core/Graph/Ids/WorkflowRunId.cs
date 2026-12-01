using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Graph.Ids;

/// <summary>A run's id, '&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;' ('contract-drift@3:12'): the 12th run of revision 3. Not a branch or session name (it holds '@' and ':'); the launch id keys those.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<WorkflowRunId>))]
public readonly partial struct WorkflowRunId : ITypedId<WorkflowRunId, string>
{
    /// <summary>The run id of one occurrence of a revision.</summary>
    /// <param name="slug">The workflow.</param>
    /// <param name="revision">The revision the run uses, 1 or more.</param>
    /// <param name="occurrence">The run's number among that revision's runs, 1 or more.</param>
    /// <returns>The id.</returns>
    public static WorkflowRunId Of(WorkflowSlug slug, int revision, int occurrence) =>
        From(string.Create(CultureInfo.InvariantCulture, $"{slug.Value}@{revision}:{occurrence}"));

    /// <summary>
    /// The id a test run hands back for a 'run_workflow' call it only recorded (#3744). It is never the id of a real run: a stand-in is no run at all, and every run reader refuses it.
    /// </summary>
    /// <param name="slug">The workflow the call named.</param>
    /// <returns>The stand-in id.</returns>
    public static WorkflowRunId StandIn(WorkflowSlug slug) => From($"{StandInPrefix}{slug.Value}@1:1");

    /// <summary>True for an id made by <see cref="StandIn"/>.</summary>
    public bool IsStandIn => Value.StartsWith(StandInPrefix, StringComparison.Ordinal);

    // why: a slug is lowercase only, so an uppercase prefix names no workflow and no live run can ever have this id; the characters stay within a record key's (letters, digits, '-', '@', ':'), and the longest id is 5 + 63 + 6 = 74 of the 96 allowed
    private const string StandInPrefix = "TEST-";

    /// <summary>The run's number among its revision's runs (the part after the ':').</summary>
    public int Occurrence => int.Parse(Value.AsSpan(Value.IndexOf(':', StringComparison.Ordinal) + 1), NumberStyles.None, CultureInfo.InvariantCulture);

    private static Vogen.Validation Validate(string value) =>
        Shape.IsMatch(value) && FitsInt(value) ? Vogen.Validation.Ok : Vogen.Validation.Invalid("A run id is '<slug>@<revision>:<occurrence>', both numbers 1 or more and the occurrence at most 2147483647 (a test run's stand-in for a call it only recorded has 'TEST-' before the slug)");

    // why: the occurrence reads as an int, and ten digits hold more than an int does (spec 2026-11-12 §3.2: live runs use nine digits, test runs count from 1,000,000,000 up to the int ceiling)
    private static bool FitsInt(string value) =>
        int.TryParse(value.AsSpan(value.IndexOf(':', StringComparison.Ordinal) + 1), NumberStyles.None, CultureInfo.InvariantCulture, out _);

    [GeneratedRegex("^(TEST-)?[a-z0-9][a-z0-9-]{0,62}@[1-9][0-9]{0,8}:[1-9][0-9]{0,9}\\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shape { get; }
}
