namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>Where a recheck request came from. Every source goes through the same fence.</summary>
public enum RecheckSource
{
    /// <summary>A forge event: a push, a changed review or check.</summary>
    Event = 1,

    /// <summary>A person pressed Recheck.</summary>
    Manual = 2,

    /// <summary>The recovery poll.</summary>
    Schedule = 3,

    /// <summary>A board card's plan event, before the card has a draft.</summary>
    PlanIntake = 4,
}
