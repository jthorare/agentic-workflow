using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-WORKSHOP-001: the worktree has no workshop file.</summary>
    public static readonly ErrorDefinition WorkshopFileMissing = new("SND-WORKSHOP-001", ErrorKind.NotFound, "This worktree has no .agentic-workflow/workshop.json, the file that says how to start its app");

    /// <summary>SND-WORKSHOP-002: the workshop file breaks a rule; the message names the step.</summary>
    public static readonly ErrorDefinition WorkshopFileInvalid = new("SND-WORKSHOP-002", ErrorKind.Invalid, "The workshop file isn't valid");

    /// <summary>SND-WORKSHOP-003: the steps in the file are not the ones the person saw.</summary>
    public static readonly ErrorDefinition WorkshopChanged = new("SND-WORKSHOP-003", ErrorKind.Conflict, "The steps changed since you read them (fix: sindri workshop show)");

    /// <summary>SND-WORKSHOP-004: the file with the approvals can't be read or written, so nothing counts as approved.</summary>
    public static readonly ErrorDefinition WorkshopApprovalsUnusable = new("SND-WORKSHOP-004", ErrorKind.Unavailable, "The workshop approvals can't be read or written");

    /// <summary>Nothing in the checkout says how its app starts, so there is no draft.</summary>
    public static readonly ErrorDefinition WorkshopNothingToDraft = new("SND-WORKSHOP-009", ErrorKind.NotFound, "Sindri found nothing that says how this app starts");

    /// <summary>The checkout has a workshop file already; a draft never replaces it.</summary>
    public static readonly ErrorDefinition WorkshopFileExists = new("SND-WORKSHOP-010", ErrorKind.Conflict, "This checkout already has a workshop file");

    private static ErrorDefinition[] EveryWorkshop() => [WorkshopFileMissing, WorkshopFileInvalid, WorkshopChanged, WorkshopApprovalsUnusable, WorkshopNothingToDraft, WorkshopFileExists];
}
