namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>A requirement's proof state for one target.</summary>
public enum RequirementState
{
    /// <summary>Proven on this target with evidence that is current.</summary>
    Verified = 1,

    /// <summary>Another pull request owns it; the decision holds with PROOF-SIBLING-ONLY until the combined audit (position 15).</summary>
    AssignedElsewhere = 2,

    /// <summary>Deferred by an approved amendment.</summary>
    Deferred = 3,

    /// <summary>Proven, but on another head or base.</summary>
    Stale = 4,

    /// <summary>Not proven.</summary>
    Missing = 5,
}
