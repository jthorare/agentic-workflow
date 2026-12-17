namespace Aw.Sindri.Core.Home;

/// <summary>One surface's report of one decision in one pass (issue 5250): which decision, where it shows, the row as that surface words it and the facts it knows.</summary>
/// <param name="Key">The decision's identity (<see cref="HomeDecisionIdentity"/>).</param>
/// <param name="Surface">Where it shows.</param>
/// <param name="Row">The row in this surface's words; its id, version, state and source are replaced when the decision's row is built.</param>
/// <param name="Facts">The facts this surface knows.</param>
/// <param name="Urgency">How much waits on it.</param>
/// <param name="NextAction">What the owner does next, in words.</param>
/// <param name="Project">The project, or null when this surface doesn't know it.</param>
/// <param name="Card">The board card, or null when this surface doesn't know it.</param>
/// <param name="Answered">True when this surface says the ask with these facts is answered. A surface that only stops reporting a decision does not answer it.</param>
/// <param name="CardHint">What this surface knows of the work the decision belongs to, for <see cref="HomeCardLink"/>; null when it knows nothing.</param>
public sealed record HomeSighting(string Key, HomeSurface Surface, HomeRow Row, HomeDecisionFacts Facts, HomeUrgency Urgency, string NextAction, string? Project = null, Ids.HomeRowId? Card = null, bool Answered = false, HomeCardHint? CardHint = null)
{
    /// <summary>The report of a surface whose source has a fact that the decision Home holds is answered, when the source no longer lists the decision itself.</summary>
    /// <param name="held">The decision's row.</param>
    /// <param name="surface">The surface that is answered.</param>
    /// <returns>The report, with the held row's own facts: it answers the ask Home shows.</returns>
    public static HomeSighting AnsweredOf(HomeRow held, HomeSurface surface)
    {
        ArgumentNullException.ThrowIfNull(held);
        var decision = held.Decision ?? throw new ArgumentException("the row is not a decision", nameof(held));
        return new HomeSighting(decision.Key, surface, held, decision.Facts, decision.Urgency, decision.NextAction, decision.Project, decision.Card, Answered: true);
    }
}
