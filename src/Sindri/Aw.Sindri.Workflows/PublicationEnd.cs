using System.Globalization;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>How an address-review node leaves once publication is settled or given up. Both null: by the skill's own outcome.</summary>
/// <param name="Failure">Why the node fails.</param>
/// <param name="Branch">The only branch the node leaves by, so nothing on its default edge reads the same head again.</param>
internal sealed record PublicationEnd(string? Failure = null, string? Branch = null)
{
    /// <summary>The branch of a node whose PR was merged or closed while its fix wasn't on it.</summary>
    public const string PrClosed = "prClosed";

    /// <summary>Reads the end from the last state.</summary>
    /// <param name="ask">The fix looked for.</param>
    /// <param name="state">The last read.</param>
    /// <returns>The end.</returns>
    public static PublicationEnd Of(PrPublication ask, PrPublicationState state)
    {
        if (ask.Unchanged && string.Equals(state.Head, ask.Commit, StringComparison.OrdinalIgnoreCase))
        {
            return new(Branch: RunSkillBlock.NoChangeOutcome);
        }

        if (state.Closed && !state.Holds)
        {
            return new(Branch: PrClosed);
        }

        return PrPublication.SettledBy(state)
            ? new()
            : new(Failure: string.Create(CultureInfo.InvariantCulture, $"unpublished: {ask.Commit} did not reach PR #{ask.Number} in time (its head is {state.Head ?? "unreadable"}; push the fix to the PR's branch and run again)"));
    }
}
