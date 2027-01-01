using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>Expected errors for the workshop chaos scheduler and D5 trust guard.</summary>
public static class ChaosErrors
{
    /// <summary>SND-CHAOS-001: D5 trust guard refused a write/mutation chaos rule on a Foreign or Preview origin.</summary>
    public static readonly ErrorDefinition TrustRefused = new(
        "SND-CHAOS-001",
        ErrorKind.Forbidden,
        "Write or mutation chaos rules are refused on Foreign and Preview origins.");

    /// <summary>SND-CHAOS-002: chaos rule configuration is invalid.</summary>
    public static readonly ErrorDefinition InvalidRule = new(
        "SND-CHAOS-002",
        ErrorKind.Invalid,
        "The chaos rule configuration is invalid.");

    /// <summary>SND-CHAOS-003: a chaos rule with the same id already exists.</summary>
    public static readonly ErrorDefinition DuplicateRule = new(
        "SND-CHAOS-003",
        ErrorKind.Conflict,
        "A chaos rule with this id is already active.");

    /// <summary>SND-CHAOS-004: the chaos rule table reached its capacity limit.</summary>
    public static readonly ErrorDefinition RuleLimitReached = new(
        "SND-CHAOS-004",
        ErrorKind.Conflict,
        "The chaos schedule has reached its maximum rule capacity.");
}
