using Aw.Meta.Core.Events;

namespace Aw.Meta.Features.ProblemSync;

/// <summary>What meta remembers of one open problem between two syncs.</summary>
/// <param name="Kind">The problem's kind.</param>
/// <param name="Resource">What to fix.</param>
/// <param name="Tool">The tool that failed.</param>
/// <param name="Failures">Failures recorded.</param>
/// <param name="Denies">Calls denied.</param>
/// <param name="Advisories">Calls advised on.</param>
internal sealed record ProblemState(string Kind, string Resource, string Tool, int Failures, int Denies, int Advisories)
{
    internal string Tier => ProblemTier.Of(Failures);

    /// <summary>What to remember of a problem the file holds.</summary>
    internal static ProblemState Of(ProblemFacts problem) => new(problem.Kind, problem.Resource, problem.Tool, problem.Failures, problem.Denies, problem.Advisories);

    /// <summary>The remembered problem as an event carries it; the count of different error texts is not remembered.</summary>
    internal ProblemFacts Facts(string key) => new(key, Kind, Resource, Tool, Failures, Denies, Advisories, DistinctErrors: null);
}
