using Aw.Kernel;

namespace Aw.Workshop.Core;

/// <summary>Stable errors returned by Workshop through the Sindri API.</summary>
public static class WorkshopErrors
{
    /// <summary>SND-WORKSHOP-001: the worktree has no workshop file.</summary>
    public static readonly ErrorDefinition WorkshopFileMissing = new("SND-WORKSHOP-001", ErrorKind.NotFound,
        "This worktree has no .agentic-workflow/workshop.json, the file that says how to start its app");

    /// <summary>SND-WORKSHOP-002: the workshop file breaks a rule; the message names the step.</summary>
    public static readonly ErrorDefinition WorkshopFileInvalid = new("SND-WORKSHOP-002", ErrorKind.Invalid,
        "The workshop file isn't valid");

    /// <summary>SND-WORKSHOP-003: the steps in the file are not the ones the person saw.</summary>
    public static readonly ErrorDefinition WorkshopChanged = new("SND-WORKSHOP-003", ErrorKind.Conflict,
        "The steps changed since you read them (fix: sindri workshop show)");

    /// <summary>SND-WORKSHOP-004: the file with the approvals can't be read or written, so nothing counts as approved.</summary>
    public static readonly ErrorDefinition WorkshopApprovalsUnusable = new("SND-WORKSHOP-004", ErrorKind.Unavailable,
        "The workshop approvals can't be read or written");

    /// <summary>SND-WORKSHOP-005: no person approved these steps, so nothing starts, whoever asks.</summary>
    public static readonly ErrorDefinition WorkshopNotApproved = new("SND-WORKSHOP-005", ErrorKind.Conflict,
        "Nobody approved these steps yet (fix: sindri workshop show)");

    /// <summary>SND-WORKSHOP-006: the app of this worktree is open already.</summary>
    public static readonly ErrorDefinition WorkshopAlreadyRuns = new("SND-WORKSHOP-006", ErrorKind.Conflict,
        "The app of this worktree already runs");

    /// <summary>SND-WORKSHOP-007: no run has this id since Sindri started.</summary>
    public static readonly ErrorDefinition WorkshopRunUnknown = new("SND-WORKSHOP-007", ErrorKind.NotFound,
        "No workshop run has this id");

    /// <summary>SND-WORKSHOP-008: the run couldn't begin, so nothing was started.</summary>
    public static readonly ErrorDefinition WorkshopNotStarted = new("SND-WORKSHOP-008", ErrorKind.Unavailable,
        "The app wasn't started");

    /// <summary>Nothing in the checkout says how its app starts, so there is no draft.</summary>
    public static readonly ErrorDefinition WorkshopNothingToDraft = new("SND-WORKSHOP-009", ErrorKind.NotFound,
        "Sindri found nothing that says how this app starts");

    /// <summary>The checkout has a workshop file already; a draft never replaces it.</summary>
    public static readonly ErrorDefinition WorkshopFileExists = new("SND-WORKSHOP-010", ErrorKind.Conflict,
        "This checkout already has a workshop file");

    /// <summary>SND-WORKSHOP-011: duplicate webhook replay is only allowed on an Owned workshop world.</summary>
    public static readonly ErrorDefinition WorkshopDuplicateRefused = new("SND-WORKSHOP-011", ErrorKind.Forbidden,
        "Duplicate webhook replay requires an Owned workshop world");

    /// <summary>SND-WORKSHOP-012: the HTTP surface target URL or request is invalid.</summary>
    public static readonly ErrorDefinition WorkshopHttpInvalid = new("SND-WORKSHOP-012", ErrorKind.Invalid,
        "The HTTP surface target or request is invalid");

    /// <summary>SND-WORKSHOP-013: the JSON path was not found in the exchange payload.</summary>
    public static readonly ErrorDefinition WorkshopJsonPathNotFound = new("SND-WORKSHOP-013", ErrorKind.NotFound,
        "The JSON path was not found in the exchange payload");

    /// <summary>SND-WORKSHOP-014: an outbound MCP server has not been approved or its fingerprint changed.</summary>
    public static readonly ErrorDefinition WorkshopMcpUnapproved = new("SND-WORKSHOP-014", ErrorKind.Forbidden,
        "This MCP server requires explicit approval before connecting");

    /// <summary>SND-WORKSHOP-015: an outbound MCP tool is not pinned in the approval store.</summary>
    public static readonly ErrorDefinition WorkshopMcpToolUnpinned = new("SND-WORKSHOP-015", ErrorKind.Forbidden,
        "This MCP tool is not pinned for execution");

    /// <summary>SND-WORKSHOP-016: an outbound MCP tool's schema digest changed since approval.</summary>
    public static readonly ErrorDefinition WorkshopMcpSchemaDrift = new("SND-WORKSHOP-016", ErrorKind.Conflict,
        "The MCP tool schema digest drifted since approval");

    /// <summary>SND-WORKSHOP-017: an outbound MCP server call failed, timed out, or returned an error.</summary>
    public static readonly ErrorDefinition WorkshopMcpCallFailed = new("SND-WORKSHOP-017", ErrorKind.Unavailable,
        "The outbound MCP call failed");

    /// <summary>SND-WORKSHOP-018: workshop_agent_read is disabled by default until explicitly enabled for the repo.</summary>
    public static readonly ErrorDefinition WorkshopAgentReadDisabled = new("SND-WORKSHOP-018", ErrorKind.Forbidden,
        "Workshop agent reads are off by default for this repo (fix: enable workshop_agent_read)");

    /// <summary>SND-WORKSHOP-019: cross-board or out-of-scope workshop tool access is refused.</summary>
    public static readonly ErrorDefinition WorkshopScopeRefused = new("SND-WORKSHOP-019", ErrorKind.Forbidden,
        "Cross-board or out-of-scope workshop access is refused");

    /// <summary>SND-WORKSHOP-020: the requested workshop evidence, capsule, or operation was not found.</summary>
    public static readonly ErrorDefinition WorkshopNotFound = new("SND-WORKSHOP-020", ErrorKind.NotFound,
        "The requested workshop item was not found");

    /// <summary>SND-WORKSHOP-021: the workshop tool request arguments are invalid.</summary>
    public static readonly ErrorDefinition WorkshopInvalidArgument = new("SND-WORKSHOP-021", ErrorKind.Invalid,
        "The workshop tool request is invalid");

    /// <summary>All Workshop errors.</summary>
    public static IReadOnlyList<ErrorDefinition> All { get; } =
    [
        WorkshopFileMissing,
        WorkshopFileInvalid,
        WorkshopChanged,
        WorkshopApprovalsUnusable,
        WorkshopNotApproved,
        WorkshopAlreadyRuns,
        WorkshopRunUnknown,
        WorkshopNotStarted,
        WorkshopNothingToDraft, WorkshopFileExists,
        WorkshopDuplicateRefused,
        WorkshopHttpInvalid,
        WorkshopJsonPathNotFound,
        WorkshopMcpUnapproved,
        WorkshopMcpToolUnpinned,
        WorkshopMcpSchemaDrift,
        WorkshopMcpCallFailed,
        WorkshopAgentReadDisabled, WorkshopScopeRefused, WorkshopNotFound, WorkshopInvalidArgument,
        Chaos.ChaosErrors.TrustRefused,
        Chaos.ChaosErrors.InvalidRule,
        Chaos.ChaosErrors.DuplicateRule,
        Chaos.ChaosErrors.RuleLimitReached,
        Personas.PersonaErrors.DuplicateId,
        Personas.PersonaErrors.DuplicateStorageKey,
        Personas.PersonaErrors.NotFound,
        Personas.PersonaErrors.Invalid,
        Multiverse.MultiverseErrors.InvalidWorldCount,
        Multiverse.MultiverseErrors.DuplicateWorld,
        Multiverse.MultiverseErrors.UnknownWorld,
        Multiverse.MultiverseErrors.SessionPaused,
        Multiverse.MultiverseErrors.EmptyTarget,
    ];
}
