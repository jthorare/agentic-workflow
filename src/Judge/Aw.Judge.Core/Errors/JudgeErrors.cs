using Aw.Kernel;

namespace Aw.Judge.Core.Errors;

/// <summary>The Judge error catalogue (codes AW-JUDGE-NNN).</summary>
public static class JudgeErrors
{
    /// <summary>AW-JUDGE-001.</summary>
    public static readonly ErrorDefinition Invalid = new("AW-JUDGE-001", ErrorKind.Invalid, "Judge input failed validation");

    /// <summary>AW-JUDGE-002: no decision has this id ('why', 'undo', 'approve').</summary>
    public static readonly ErrorDefinition UnknownDecision = new("AW-JUDGE-002", ErrorKind.NotFound, "unknown decision");

    /// <summary>AW-JUDGE-003: a decision with this id is already recorded.</summary>
    public static readonly ErrorDefinition DecisionExists = new("AW-JUDGE-003", ErrorKind.Conflict, "decision already recorded");

    /// <summary>AW-JUDGE-004: a brief for this tool use id is already saved.</summary>
    public static readonly ErrorDefinition BriefExists = new("AW-JUDGE-004", ErrorKind.Conflict, "brief already saved");

    /// <summary>AW-JUDGE-005: no brief was saved for this tool use id ('brief get').</summary>
    public static readonly ErrorDefinition NoBrief = new("AW-JUDGE-005", ErrorKind.NotFound, "no brief for tool use id");

    /// <summary>AW-JUDGE-007: config.json can't be read as a judge config; readers use the defaults, 'config set' refuses.</summary>
    public static readonly ErrorDefinition ConfigMalformed = new("AW-JUDGE-007", ErrorKind.Invalid, "invalid judge config");

    /// <summary>AW-JUDGE-010: the --providers flag or AW_JUDGE_PROVIDERS is malformed (a usage error).</summary>
    public static readonly ErrorDefinition ProvidersFlag = new("AW-JUDGE-010", ErrorKind.Invalid, "bad providers allowlist");

    /// <summary>AW-JUDGE-011: a decision row exists but a column can't be read (a timestamp that is not ISO-8601 UTC text, say); 'why' exits 2.</summary>
    public static readonly ErrorDefinition UnreadableDecision = new("AW-JUDGE-011", ErrorKind.Invalid, "decision row can't be read");

    /// <summary>AW-JUDGE-012: the provider asked for by name is excluded by the --providers / AW_JUDGE_PROVIDERS allowlist (a usage error).</summary>
    public static readonly ErrorDefinition ProviderExcluded = new("AW-JUDGE-012", ErrorKind.Invalid, "provider excluded by the providers allowlist");

    /// <summary>AW-JUDGE-013: the provider asked for by name can't be asked (its CLI is not on PATH, or it is rules, which only closes a chain).</summary>
    public static readonly ErrorDefinition ProviderUnavailable = new("AW-JUDGE-013", ErrorKind.NotFound, "provider not available");

    /// <summary>AW-JUDGE-014: no eval item has this id ('label set').</summary>
    public static readonly ErrorDefinition UnknownItem = new("AW-JUDGE-014", ErrorKind.NotFound, "unknown eval item");

    /// <summary>AW-JUDGE-015: no readable transcript ('label outcomes', 'eval import-turns').</summary>
    public static readonly ErrorDefinition NoTranscript = new("AW-JUDGE-015", ErrorKind.NotFound, "no readable transcript");

    /// <summary>AW-JUDGE-016: a model-pick input is invalid (no candidates, more than 32, a duplicate or malformed key, a blank step or an unknown kind); the call escalates as 'invalid-input'.</summary>
    public static readonly ErrorDefinition ModelPickInput = new("AW-JUDGE-016", ErrorKind.Invalid, "invalid model-pick input");

    /// <summary>Every Judge error, for ErrorCatalogue.Validate.</summary>
    public static IReadOnlyList<ErrorDefinition> All { get; } =
        [Invalid, UnknownDecision, DecisionExists, BriefExists, NoBrief, ConfigMalformed, ProvidersFlag, UnreadableDecision, ProviderExcluded,
            ProviderUnavailable, UnknownItem, NoTranscript, ModelPickInput];
}
