using Aw.Kernel;

namespace Aw.Sindri.Core;

/// <summary>The Sindri error catalogue (codes SND-AREA-NNN, docs/csharp/sindri.md).</summary>
public static partial class SindriErrors
{
    /// <summary>SND-LEASE-001: another live process holds the host lease.</summary>
    public static readonly ErrorDefinition LeaseHeld = new("SND-LEASE-001", ErrorKind.Conflict, "The host lease is held by another process");

    /// <summary>SND-LEASE-002: this process no longer holds the lease (it expired and another took it).</summary>
    public static readonly ErrorDefinition LeaseLost = new("SND-LEASE-002", ErrorKind.Conflict, "The host lease was lost");

    /// <summary>SND-LEASE-003: a write carried an epoch that isn't the current one (fencing).</summary>
    public static readonly ErrorDefinition LeaseStale = new("SND-LEASE-003", ErrorKind.Conflict, "The lease epoch is not current");

    /// <summary>SND-PROFILE-001: no profile file.</summary>
    public static readonly ErrorDefinition ProfileMissing = new("SND-PROFILE-001", ErrorKind.NotFound, "No profile found");

    /// <summary>SND-PROFILE-002: the profile doesn't parse or doesn't match the schema.</summary>
    public static readonly ErrorDefinition ProfileInvalid = new("SND-PROFILE-002", ErrorKind.Invalid, "The profile is invalid");

    /// <summary>SND-PROFILE-004: the profile file exists but can't be read (permissions, an I/O error, or a directory at its path). It is not "no profile yet": nothing may write a fresh one over it.</summary>
    public static readonly ErrorDefinition ProfileUnreadable = new("SND-PROFILE-004", ErrorKind.Unavailable, "The profile can't be read");

    /// <summary>SND-PROFILE-005: the profile file can't be written (permissions or an I/O error).</summary>
    public static readonly ErrorDefinition ProfileUnwritable = new("SND-PROFILE-005", ErrorKind.Unavailable, "The profile can't be written");

    /// <summary>SND-MODEL-001: a 'workflow.agent' model key names an agent or a state that isn't there, or a default that isn't in its list (model-pick spec §8); the message names the nearest id.</summary>
    public static readonly ErrorDefinition ModelKeyInvalid = new("SND-MODEL-001", ErrorKind.Invalid, "A model key doesn't match anything");

    /// <summary>SND-PROFILE-003: the --if-hash given isn't the live profile's hash.</summary>
    public static readonly ErrorDefinition ProfileHashMismatch = new("SND-PROFILE-003", ErrorKind.Conflict, "The hash doesn't match the profile");

    /// <summary>SND-LEDGER-001: the ledger's schema doesn't match this build.</summary>
    public static readonly ErrorDefinition LedgerSchema = new("SND-LEDGER-001", ErrorKind.Conflict, "The ledger schema doesn't match this build");

    /// <summary>SND-LEDGER-002: the ledger can't be opened or written.</summary>
    public static readonly ErrorDefinition LedgerUnavailable = new("SND-LEDGER-002", ErrorKind.Unavailable, "The ledger is unavailable");

    /// <summary>SND-API-001: the control-plane process isn't running.</summary>
    public static readonly ErrorDefinition NotRunning = new("SND-API-001", ErrorKind.Unavailable, "Sindri is not running");

    /// <summary>SND-API-002: the control-plane process didn't answer in time (the ping within 2 s, connecting within 5 s, or the call itself within AW_SINDRI_CLI_TIMEOUT when that is set).</summary>
    public static readonly ErrorDefinition ApiTimeout = new("SND-API-002", ErrorKind.Timeout, "Sindri didn't answer in time");

    /// <summary>SND-API-003: serve can't listen on the API port: another program has it, it is refused, or the host failed to start listening.</summary>
    public static readonly ErrorDefinition PortInUse = new("SND-API-003", ErrorKind.Unavailable, "The API port is in use");

    /// <summary>SND-API-004: the API answered an error without a catalogue code (a route, method or Content-Type it doesn't serve).</summary>
    public static readonly ErrorDefinition ApiNoCode = new("SND-API-004", ErrorKind.Unavailable, "The API answered without an error code");

    /// <summary>SND-API-005: a handler failed with an unexpected exception (a bug); the control plane logged it.</summary>
    public static readonly ErrorDefinition ApiInternal = new("SND-API-005", ErrorKind.Unavailable, "Internal error in the control plane");

    /// <summary>SND-API-007: an unknown X-Sindri-Caller value (or a malformed X-Sindri-Repo).</summary>
    public static readonly ErrorDefinition CallerUnknown = new("SND-API-007", ErrorKind.Invalid, "The caller header isn't one Sindri knows");

    /// <summary>SND-API-008: a command carried an Origin header (no first-party client sends one; a web page might).</summary>
    public static readonly ErrorDefinition OriginRefused = new("SND-API-008", ErrorKind.Forbidden, "Commands refuse an Origin header");

    /// <summary>SND-API-009: the command gate wasn't acquired within 5 s; another command is running.</summary>
    public static readonly ErrorDefinition CommandBusy = new("SND-API-009", ErrorKind.Unavailable, "Sindri is busy with another command");

    /// <summary>SND-AUTH-001: a human caller without the valid per-start token (missing or stale).</summary>
    public static readonly ErrorDefinition AuthTokenRequired = new("SND-AUTH-001", ErrorKind.Forbidden, "A human caller needs the per-start token");

    /// <summary>SND-AUTH-002: the caller may not run the command's action class.</summary>
    public static readonly ErrorDefinition AuthRefused = new("SND-AUTH-002", ErrorKind.Forbidden, "This caller may not run the command");

    /// <summary>SND-CLI-001: an unknown verb or option.</summary>
    public static readonly ErrorDefinition UnknownVerb = new("SND-CLI-001", ErrorKind.Invalid, "Unknown command");

    /// <summary>SND-CLI-002: the process didn't come up after starting it.</summary>
    public static readonly ErrorDefinition StartFailed = new("SND-CLI-002", ErrorKind.Unavailable, "Sindri didn't start");

    /// <summary>SND-CLI-003: bad input: a malformed CLI argument or setting (a profile hash, AW_SINDRI_PORT), or an API request body or value the control plane refused (a 400).</summary>
    public static readonly ErrorDefinition InvalidInput = new("SND-CLI-003", ErrorKind.Invalid, "Invalid command input");

    /// <summary>SND-CLI-004: 'sindri-server', which holds the control plane, isn't beside 'sindri', has no .NET runtime, or can't be run.</summary>
    public static readonly ErrorDefinition ServerMissing = new("SND-CLI-004", ErrorKind.Unavailable, "Sindri's server program can't be run");

    /// <summary>SND-SCHED-001: a background service run failed.</summary>
    public static readonly ErrorDefinition ServiceFailed = new("SND-SCHED-001", ErrorKind.Unavailable, "A background service failed");

    /// <summary>SND-SECRET-001: a secret pointer has no scheme, an unknown scheme or a malformed target.</summary>
    public static readonly ErrorDefinition SecretPointerInvalid = new("SND-SECRET-001", ErrorKind.Invalid, "The secret pointer is invalid");

    /// <summary>SND-SECRET-002: a secret pointer doesn't resolve (unset variable, missing file or entry, missing tool, timeout).</summary>
    public static readonly ErrorDefinition SecretUnresolved = new("SND-SECRET-002", ErrorKind.Unavailable, "The secret doesn't resolve");

    /// <summary>SND-SECRET-003: a file: pointer names a file others may read or write, or something that isn't a regular file.</summary>
    public static readonly ErrorDefinition SecretFileUnsafe = new("SND-SECRET-003", ErrorKind.Forbidden, "The secret file is unsafe");

    /// <summary>SND-SECRET-004: a secret couldn't be stored (neither the OS secret store nor the owner-only file took it).</summary>
    public static readonly ErrorDefinition SecretNotStored = new("SND-SECRET-004", ErrorKind.Unavailable, "Writing the secret to a secret store failed");

    /// <summary>SND-VIEW-001: the projector stalled on an event or can't run (views.db or the ledger can't be used); 'sindri views rebuild' clears an event stall or a views.db cause, 'sindri doctor' diagnoses a ledger cause.</summary>
    public static readonly ErrorDefinition ViewsStalled = new("SND-VIEW-001", ErrorKind.Unavailable, "The projector stalled on an event");

    /// <summary>SND-ITEM-404: no item has that id or alias, or a session caller may not see it (API spec §3.1).</summary>
    public static readonly ErrorDefinition ItemNotFound = new("SND-ITEM-404", ErrorKind.NotFound, "No such item");

    /// <summary>SND-ITEM-409: the item changed since the caller looked, or it is already closed (API spec §2.1).</summary>
    public static readonly ErrorDefinition ItemConflict = new("SND-ITEM-409", ErrorKind.Conflict, "The item changed since you looked");

    /// <summary>SND-REQ-001: a request has an unknown kind, no text, or more than 65,536 characters (API spec §9).</summary>
    public static readonly ErrorDefinition RequestInvalid = new("SND-REQ-001", ErrorKind.Invalid, "The request isn't valid");

    /// <summary>SND-REQ-002: too many open requests in the repo (200) or in all (500) (API spec §4.2).</summary>
    public static readonly ErrorDefinition RequestsRateLimited = new("SND-REQ-002", ErrorKind.RateLimited, "Too many open requests");

    /// <summary>SND-DEC-404: no decision has that id, or a session caller may not see it.</summary>
    public static readonly ErrorDefinition DecisionNotFound = new("SND-DEC-404", ErrorKind.NotFound, "No such decision");

    /// <summary>SND-DEC-001: the choice isn't one of the decision's options, or the note is too long.</summary>
    public static readonly ErrorDefinition DecisionInvalid = new("SND-DEC-001", ErrorKind.Invalid, "The decision's choice isn't valid");

    /// <summary>SND-JOB-404: no job has that id, or a session caller may not see it (API spec §9).</summary>
    public static readonly ErrorDefinition JobNotFound = new("SND-JOB-404", ErrorKind.NotFound, "No such job");

    /// <summary>SND-JOB-409: a job of that kind and key is already running (the error carries 'runningJob'), or the job to cancel already ended.</summary>
    public static readonly ErrorDefinition JobConflict = new("SND-JOB-409", ErrorKind.Conflict, "The job conflicts with one that is running or ended");

    /// <summary>SND-JOB-001: the process stopped while the job ran; it appears only as a job's code, never as an HTTP response.</summary>
    public static readonly ErrorDefinition JobInterrupted = new("SND-JOB-001", ErrorKind.Unavailable,
        "The job was interrupted: the process stopped while it ran");

    /// <summary>SND-JOB-002: the most jobs are running (8); start again when one ends.</summary>
    public static readonly ErrorDefinition JobsRateLimited = new("SND-JOB-002", ErrorKind.RateLimited, "Too many jobs are running");

    /// <summary>SND-JOB-003: ResumeJob named a job that isn't parked on 'model-limit' (it never was, it already resumed, or it ended).</summary>
    public static readonly ErrorDefinition JobNotWaiting = new("SND-JOB-003", ErrorKind.Conflict, "The job is not waiting for a model harness");

    /// <summary>SND-JOB-004: a refresh job wrote no progress line for 30 min and was ended as timed out (#2106); it is never retried. A job that keeps writing lines is never cut off.</summary>
    public static readonly ErrorDefinition JobStalled = new("SND-JOB-004", ErrorKind.Timeout, "The job wrote no progress line for 30 min");

    /// <summary>SND-SVC-404: no service of the profile, and no built-in, has that name (API spec §9).</summary>
    public static readonly ErrorDefinition ServiceNotFound = new("SND-SVC-404", ErrorKind.NotFound, "No such service in the profile");

    /// <summary>SND-LAUNCH-001: the terminal viewer didn't open the launch; on a tmux host the session keeps running (API P10a, UI E-5).</summary>
    public static readonly ErrorDefinition LaunchViewerFailed = new("SND-LAUNCH-001", ErrorKind.Unavailable, "The terminal didn't open the launch");

    /// <summary>SND-LAUNCH-002: no terminal viewer is available here (launcher L-3: 'no terminal viewer', not 'no Warp').</summary>
    public static readonly ErrorDefinition LaunchNoViewer = new("SND-LAUNCH-002", ErrorKind.Unavailable, "There is no terminal viewer here");

    /// <summary>SND-LAUNCH-003: the agent CLI isn't on the login PATH, or the target isn't in the catalog (detail 'not-in-catalog').</summary>
    public static readonly ErrorDefinition LaunchAgentMissing = new("SND-LAUNCH-003", ErrorKind.NotFound, "The agent CLI isn't available");

    /// <summary>SND-LAUNCH-004: the item's repo isn't on disk.</summary>
    public static readonly ErrorDefinition LaunchRepoMissing = new("SND-LAUNCH-004", ErrorKind.NotFound, "The repo isn't on disk");

    /// <summary>SND-LAUNCH-404: no launch has that id, or a session caller may not see it.</summary>
    public static readonly ErrorDefinition LaunchNotFound = new("SND-LAUNCH-404", ErrorKind.NotFound, "No such launch");

    /// <summary>SND-LAUNCH-006: there is no session to resume or attach to; the mode falls back to Open.</summary>
    public static readonly ErrorDefinition LaunchNoSession = new("SND-LAUNCH-006", ErrorKind.NotFound, "There is no session to resume or attach to");

    /// <summary>SND-LAUNCH-007: the launch was interrupted (Sindri restarted mid-launch, or the request passed its 60 s deadline); it is never retried on its own.</summary>
    public static readonly ErrorDefinition LaunchInterrupted = new("SND-LAUNCH-007", ErrorKind.Unavailable, "The launch was interrupted");

    /// <summary>SND-LAUNCH-008: a launch is already in progress for the item.</summary>
    public static readonly ErrorDefinition LaunchInProgress = new("SND-LAUNCH-008", ErrorKind.Conflict, "A launch is already in progress for the item");

    /// <summary>SND-LAUNCH-009: the launch timed out, or tmux could not start the session (missing, too old, broken or refused); a session or a window may still have opened.</summary>
    public static readonly ErrorDefinition LaunchTimedOut = new("SND-LAUNCH-009", ErrorKind.Timeout,
        "The launch timed out, or tmux could not start the session");

    /// <summary>SND-LAUNCH-010: the target's spend today reached its dailyBudget, or a budget is set on a target with no usage reader (detail 'no-usage-reader').</summary>
    public static readonly ErrorDefinition LaunchBudgetReached = new("SND-LAUNCH-010", ErrorKind.RateLimited, "The target's daily budget is reached");

    /// <summary>SND-LAUNCH-012: the agent entry isn't approved for unattended Steps (detail 'not-approved' or 'hash-changed'; launcher SL8).</summary>
    public static readonly ErrorDefinition LaunchNotApproved = new("SND-LAUNCH-012", ErrorKind.Forbidden,
        "This agent entry isn't approved for unattended Steps");

    /// <summary>SND-MODEL-003: no model is left for a step after its floor, the profile's cap or pin and the challenger rule (model-pick spec §12); the step parks with the fix.</summary>
    public static readonly ErrorDefinition ModelNoneAllowed = new("SND-MODEL-003", ErrorKind.Conflict, "No model is allowed for this step");

    /// <summary>SND-MODEL-004: the launch probe couldn't read an agent's model list (the command failed, took over 5 s, or isn't there). Informational: shown as 'no-model-list' in the target's limits, never fails a launch (model-pick spec §3).</summary>
    public static readonly ErrorDefinition ModelListUnavailable = new("SND-MODEL-004", ErrorKind.Unavailable, "The agent's model list couldn't be read");

    /// <summary>SND-MODEL-005: a person picked another agent or model for a session whose agent can't be replaced now (issue 5696).</summary>
    public static readonly ErrorDefinition ModelPickLocked = new("SND-MODEL-005", ErrorKind.Conflict, "This session's agent can't be switched");

    /// <summary>SND-LAUNCH-030: the agent entry's session id pattern timed out on an id, so the id was refused unjudged (not as a mismatch). -014 to -021 are the sandbox spec's.</summary>
    public static readonly ErrorDefinition LaunchSessionIdTimedOut = new("SND-LAUNCH-030", ErrorKind.Unavailable, "The session id pattern timed out");

    /// <summary>SND-LAUNCH-028: no agent in the catalog may run an unattended Step (none is approved for Steps), so the challenger has nowhere to run; the Step parks with the fix (#1008).</summary>
    public static readonly ErrorDefinition LaunchNoUsableAgent = new("SND-LAUNCH-028", ErrorKind.Conflict, "No agent may run this Step");

    /// <summary>SND-LAUNCH-029: a fact a Step reads would be written over a file git tracks in the Step's worktree; the launch is refused and the file is left as it is.</summary>
    public static readonly ErrorDefinition LaunchFactFileTracked = new("SND-LAUNCH-029", ErrorKind.Conflict,
        "A Step's fact file would overwrite a tracked file");

    /// <summary>SND-LAUNCH-022: the pre-push guard of a Step's worktree could not be written, so the Step is not launched without it.</summary>
    public static readonly ErrorDefinition LaunchPrePushForeign = new("SND-LAUNCH-022", ErrorKind.Conflict, "The Step's pre-push guard could not be written");

    /// <summary>SND-LAUNCH-024: the agent CLI's trust file can't be updated for the Step's worktree (unparseable, locked or not writable); the file is left untouched and the launch is refused.</summary>
    public static readonly ErrorDefinition LaunchTrustUnavailable = new("SND-LAUNCH-024", ErrorKind.Unavailable,
        "The agent CLI's trust file couldn't be updated");

    /// <summary>SND-LAUNCH-025: the launcher's host is T3 and T3 Code can't be reached (not running, its 't3' CLI missing, or a tool call failed); nothing starts.</summary>
    public static readonly ErrorDefinition LaunchT3Unavailable = new("SND-LAUNCH-025", ErrorKind.Unavailable, "T3 Code can't be reached");

    /// <summary>SND-LAUNCH-026: the launcher's host is T3 and no T3 Code project contains the repo; nothing starts (fix: 't3 project add &lt;repo&gt;').</summary>
    public static readonly ErrorDefinition LaunchT3NoProject = new("SND-LAUNCH-026", ErrorKind.Invalid, "The repo isn't a T3 Code project");

    /// <summary>SND-LAUNCH-027: the launcher's host is T3 and T3 has no enabled provider for the launch's agent (claude-code, codex, cursor); nothing starts.</summary>
    public static readonly ErrorDefinition LaunchT3NoProvider = new("SND-LAUNCH-027", ErrorKind.Invalid, "T3 Code can't run that agent");

    /// <summary>SND-LAUNCH-013: a Step asked for a model or a policy, and the entry's matching form is 'none'; nothing launches (launcher L-17).</summary>
    public static readonly ErrorDefinition LaunchFormUnsupported = new("SND-LAUNCH-013", ErrorKind.Invalid,
        "The agent entry can't express the Step's model or policy");

    /// <summary>SND-AUTH-003: the launch secret doesn't match an open launch, or the run was taken over (API spec §8.1).</summary>
    public static readonly ErrorDefinition AuthLaunchSecret = new("SND-AUTH-003", ErrorKind.Forbidden, "The launch secret doesn't match an open launch");

    /// <summary>SND-LAUNCH-011: launcher.json or an agent entry in it isn't valid (launcher spec §4); the defaults are used.</summary>
    public static readonly ErrorDefinition LauncherInvalid = new("SND-LAUNCH-011", ErrorKind.Invalid, "launcher.json isn't valid");

    /// <summary>SND-SESSION-001: one of the collector's sources failed or overran in a pass; a problem row beside a normal list.</summary>
    public static readonly ErrorDefinition SessionSourceFailed = new("SND-SESSION-001", ErrorKind.Unavailable, "A session source failed in the last pass");

    /// <summary>SND-SESSION-002: the session collector can't run here (collector spec CA-5): unsupported-platform, proc-unreadable or disabled.</summary>
    public static readonly ErrorDefinition SessionsUnavailable = new("SND-SESSION-002", ErrorKind.Unavailable, "The session collector can't run here");

    /// <summary>SND-SESSION-003: a test override (AW_SESSIONS_PROC_ROOT, AW_SESSIONS_CLAUDE_DIR) is set in this run; informational, one problem row beside a normal list.</summary>
    public static readonly ErrorDefinition SessionsTestOverride = new("SND-SESSION-003", ErrorKind.Unavailable, "A test override is set in this run");

    /// <summary>SND-SESSION-404: no live session has that ref, or it is outside a session caller's repo (collector spec CA-5).</summary>
    public static readonly ErrorDefinition SessionNotFound = new("SND-SESSION-404", ErrorKind.NotFound, "No such live session");

    /// <summary>SND-SESSION-409: the session at that ref is a different process than the caller looked at (collector spec CA-4, CA-5, CA-9).</summary>
    public static readonly ErrorDefinition SessionConflict = new("SND-SESSION-409", ErrorKind.Conflict, "The session at that ref is a different process");

    /// <summary>SND-SETUP-001: the folder to add is missing, is not a git checkout, is unreadable, is inside the Sindri home, is '/', is the home folder, or contains the Sindri home (setup-once spec §7.6).</summary>
    public static readonly ErrorDefinition SetupFolderInvalid = new("SND-SETUP-001", ErrorKind.Invalid,
        "That folder can't be added as a repo (fix: pick the repo's top folder)");

    /// <summary>SND-SETUP-002: the repo is already in the profile, or its name collides with another repo's.</summary>
    public static readonly ErrorDefinition SetupRepoExists = new("SND-SETUP-002", ErrorKind.Conflict,
        "That repo is already in the profile, or its name is taken (fix: pick another folder, or give a different name)");

    /// <summary>SND-SETUP-003: the app's confirmation was not given: a hold that was too short, an answer less than 2 seconds after the challenge, or the wrong kind of answer.</summary>
    public static readonly ErrorDefinition SetupConfirmationRefused = new("SND-SETUP-003", ErrorKind.Forbidden,
        "The confirmation was not given (fix: for a held one, hold the button for the full time or type the text; for a typed one, type the text exactly)");

    /// <summary>SND-SETUP-004: RegisterMcp for a repo the profile does not name.</summary>
    public static readonly ErrorDefinition SetupRepoNotInProfile = new("SND-SETUP-004", ErrorKind.Conflict,
        "The profile does not name that repo (fix: add the repo, then try again)");

    /// <summary>SND-FORGE-001: a pull-request call while the profile names no forge ('workflow.forge.adapter' is absent).</summary>
    public static readonly ErrorDefinition NoForge = new("SND-FORGE-001", ErrorKind.Conflict,
        "No forge is configured (fix: set workflow.forge.adapter in the profile)");

    /// <summary>SND-FORGE-002: the forge port refused the call: a host outside 'workflow.forge.hosts', a missing or rejected credential, input the forge doesn't accept.</summary>
    public static readonly ErrorDefinition ForgeRefused = new("SND-FORGE-002", ErrorKind.Forbidden, "The forge refused the call");

    /// <summary>SND-FORGE-003: the forge has no such pull request.</summary>
    public static readonly ErrorDefinition ForgeNotFound = new("SND-FORGE-003", ErrorKind.NotFound, "The forge has no such pull request");

    /// <summary>SND-FORGE-004: the forge can't be reached, is rate limiting, or a push failed.</summary>
    public static readonly ErrorDefinition ForgeUnavailable = new("SND-FORGE-004", ErrorKind.Unavailable, "The forge is unavailable");

    /// <summary>SND-FORGE-005: the forge refused this request for one repo (an HTTP 403 that is not a rate limit); the credential is fine and other repos can still be read.</summary>
    public static readonly ErrorDefinition ForgeRepoRefused = new("SND-FORGE-005", ErrorKind.Forbidden, "The forge refused this request for the repo");

    /// <summary>SND-FORGE-006: the forge answered that the repo's organization has not authorized this token for SAML SSO (AW-FORGE-010). The token is good and other organizations' repos can still be read; a new sign-in changes nothing.</summary>
    public static readonly ErrorDefinition ForgeSsoRequired = new("SND-FORGE-006", ErrorKind.Forbidden, "The organization needs this token authorized for SSO");

    /// <summary>SND-ENGINE-001: the Temporal server, or the SDK call to it, didn't answer (API spec §3.8, E-30).</summary>
    public static readonly ErrorDefinition EngineUnavailable = new("SND-ENGINE-001", ErrorKind.Unavailable,
        "The Temporal server didn't answer (fix: sindri doctor; sindri serve starts the dev server)");

    /// <summary>SND-ENGINE-404: Temporal has no execution for that address, a retention edge (API spec §3.8, E-30).</summary>
    public static readonly ErrorDefinition EngineNotFound = new("SND-ENGINE-404", ErrorKind.NotFound, "Temporal has no execution for that address");

    /// <summary>Every Sindri error, for ErrorCatalogue.Validate.</summary>
    public static IReadOnlyList<ErrorDefinition> All => field ??= Every();

    // A method, not a static initializer: the codes live in several partial files, whose static initializers run in file order.
    private static ErrorDefinition[] Every() => [.. EveryCore(), .. EveryFeatures()];

    private static ErrorDefinition[] EveryCore() =>
    [
        LeaseHeld, LeaseLost, LeaseStale, ProfileMissing, ProfileInvalid, ProfileUnreadable, ProfileUnwritable, ModelKeyInvalid, ProfileHashMismatch,
        LedgerSchema, LedgerUnavailable, NotRunning, ApiTimeout, PortInUse, ApiNoCode, ApiInternal,
        CallerUnknown, OriginRefused, CommandBusy, AuthTokenRequired, AuthRefused, UnknownVerb, StartFailed,
        InvalidInput, ServerMissing, ServiceFailed, ViewsRebuilding, ViewsBehind, StreamsFull, ViewsStalled,
        BoardNotFound, GatewayOff, GatewayNoRepo, GatewayUnauthorized,
        GatewayRepoMismatch, RexUnavailable, ItemNotFound, ItemConflict, RequestInvalid, RequestsRateLimited, DecisionNotFound, DecisionInvalid,
        JobNotFound, JobConflict, JobInterrupted, JobsRateLimited, JobNotWaiting, JobStalled, ServiceNotFound, SecretNotStored, SecretPointerInvalid,
        SecretUnresolved, SecretFileUnsafe, IndexTokenUnresolved, IndexRepoUnreadable, IndexNotInProfile, IndexOnyxLeftover, IndexOnyxInProfile,
        LaunchNotFound, LaunchViewerFailed, LaunchNoViewer, LaunchAgentMissing, LaunchRepoMissing, LaunchNoSession, LaunchInterrupted, LaunchInProgress,
        LaunchTimedOut, LaunchBudgetReached,
        LauncherInvalid, LaunchNotApproved, LaunchFormUnsupported, LaunchPrePushForeign, LaunchTrustUnavailable, LaunchFactFileTracked, LaunchT3Unavailable,
        LaunchT3NoProject, LaunchT3NoProvider,
        LaunchSandboxUnavailable, LaunchUnconfinable, LaunchSelfCheckFailed, LaunchLoginUnavailable, LaunchGitHubTokenFailed, LaunchLimitHit, LaunchSessionWait,
        ModelPickLocked,
        LaunchPrepareFailed, SandboxAllowRefused, LaunchSessionIdTimedOut, LaunchNoUsableAgent, ModelNoneAllowed, ModelListUnavailable, AuthLaunchSecret,
        SessionSourceFailed, SessionsUnavailable, SessionsTestOverride, SessionNotFound, SessionConflict,
        WorktreeInvalid, WorktreeConflict, WorktreeGitFailed, WorktreeDirty, WorktreeQuota, WorktreeUnknown, WorktreeInUse, WorktreeBaseUnknown,
        WorktreeRegistryUnusable, WorktreeTerraformRootClaimed, SetupFolderInvalid, SetupRepoExists, SetupConfirmationRefused, SetupRepoNotInProfile,
        SetupScanRootInvalid, SetupRestartRunsOpen, SetupNoRepoToAdd, SetupInstallUnfinished, SetupServeDidNotStart, SetupOauthBlocked, SetupNoClientId,
        SetupPassTimedOut, SetupPassFailed,
        NoForge, ForgeRefused, ForgeNotFound, ForgeUnavailable, ForgeRepoRefused, ForgeSsoRequired, EngineUnavailable, EngineNotFound, GatewayUnreachable,
        GatewayBadFrame, GatewayBadReply, QuotaCapReached, QuotaUnknown, QuotaReservationInvalid, ExtraUsageUnknown,
        InvalidQuery, RouteRemoved, HandoffTooLarge,
        HandoffRateLimited,
        SelfHealDraftUnwritable,
        ProjectAlreadyOnPage, ProjectFactsUnavailable, ProjectNotSynced, ProjectInvalid, ProjectNotFound, ProjectConflict,
    ];

    private static ErrorDefinition[] EveryFeatures() =>
    [
        GraphInvalid, GraphFindings, GraphUnknownBlock, GraphBadReference, GraphBadExpression, GraphBadCron, GraphStaleRevision, GraphNotFound, GraphSlugTaken,
        GraphIdTaken, GraphArchived, GraphRunIdTaken, GraphRunNotFound, GraphBlockFailed, GraphPromptAnswer, GraphPromptFieldEmpty,
        GraphPromptCouldNotAnswer, GraphOverBudget, GraphRunControlsPending, GraphNotActive, GraphBadPayload, GraphRunEnded, GraphOutputTruncated,
        GraphOpInvalid, GraphRunLoop, GraphResultUnavailable, GraphNodeNotWaiting, GraphNodeNotTakenOver, GraphDeleteActive, GraphDeleteRunInFlight,
        GraphNotWaiting, GraphSetupRunRefused, GraphReferenceToContinuedFailure, GraphRerunNotEnded, GraphRerunUpstreamNotDone,
        GraphRerunBranchNotTaken, GraphRunsFilterInvalid, GraphContinueRefused,
        GraphQuestionVersionMismatch, GraphQuestionExpired, GraphResumeBranchChanged, GraphResumeCardPaused, GraphWorkflowReplaced, GraphResumeAlreadyClaimed,
        GraphResumeDisabled, GraphRequestIdReused, GraphInputsRefused, GraphRunBusy,
        SkillResultUnreadable, SkillResultWrongSkill, SkillVerdictUnmapped, SkillOutputInvalid, SkillRequirementMissing, SkillPrInputInvalid,
        SkillAgentCopyDiffers, SkillPrFetchFailed,
        ReviewInvalid, ReviewProjectUnknown, ReviewCommandCheck, ReviewNotSynced, ReviewFixNotPosted, ReviewCommentNotPosted, ReviewHeadMoved,
        ReviewSubmitInvalid, ReviewSecretRefused, ReviewRejected, ReviewSubmitUnavailable, ReviewRepoUnsynced, ReviewNoLogin,
        ReviewNoConnection, ReviewSignInAgain, ReviewPrNotFound, ReviewOfflineUncached,
        ReadyPolicyInvalid, ReadyProofUnavailable, ReadyReceiptsUnavailable, ReadyRecordFailed, ReadyProofNotRead, ReadyReceiptRefused,
        ReadyReceiptKeysUnreadable,
        RecheckStale, RecheckTargetMoved, RecheckCardChanged, RecheckSlotRace, RecheckUnavailable, RecheckSlotUnreadable,
        LibraryDocNotFound, LinearTeamNotPicked, LinearNothingStored, LinearNoWriteKey, LinearBadValue, LinearNoAnswer, LinearWriteKeySameAsRead,
        LinearNoKeychain,
        ConnectionNotFound, ConnectionNeedsSignIn, ConnectionSignInTimeout, ConnectionStateMismatch, ConnectionRefreshFailed, ConnectionSecretUnavailable,
        ConnectionNeedsClientId, ConnectionNameInvalid, ConnectionConsentDenied, ConnectionExists, ConnectionKindNoSignIn,
        ConnectionRateLimited, ConnectionProviderChanged, ConnectionCursorRejected, ConnectionRunIdsHeld, ConnectionWatched, ConnectionPresetMissing,
        ConnectionNameReserved, ConnectionKeyRefused, ConnectionKeyUnchecked, ConnectionKeyRateLimited, ConnectionSsoRequired,
        InboxContractViolation, InboxClaimLost, InboxOfferGone, InboxSubmitFailed, InboxUnavailable, InboxHostNotAllowed,
        MemoryNotFound, MemoryNameTaken, MemoryFactInvalid, MemoryEmbedUnavailable, MemoryMatchLevelInvalid, MemoryNameInvalid, MemoryExpiryPast,
        ResourceDiskOverSize, ResourceNameClash, ResourcePurgeRefused, ResourcePathEscapes, ResourceSandboxOverCap, ResourceInvalid, ResourceDiskUnmeasured,
        ResourcePurgeFailed,
        GraphCallDepth, GraphSelfStart, GraphHttpRefused, GraphHttpFailed, GraphOnlyTriggerReplaceable, GraphNotBuilt,
        CodeCompileFailed, CodeTimeout, CodeMemory, CodeFailed, CodeRunnerUnavailable,
        ToolkitNotBuilt, ToolkitTestsFailed, ToolkitManifestInvalid, ToolkitProcessDied, ToolkitPaused, ToolkitCallTimedOut, ToolkitToolUnknown,
        ToolkitSandboxUnavailable, ToolkitNotFound, ToolkitNameInvalid, ToolkitToolFailed, ToolkitExists, ToolkitCreateFailed,
        ProposalNotFound, ProposalNotRejectable, ProposalNotReleasable,
        TriageHighRisk, TriageSettled, TriageNotHeld, TriageNotFound,
        .. EveryTodo(),
        .. EveryHome(),
        .. EveryMessages(),
        .. EveryAgentStart(), .. EveryBoards(), .. EveryCanvases(), .. EveryOutcomes(), .. EveryRemote(), .. EveryTunnel(),
        .. EveryMate(), .. EveryMissions(), .. EveryWake(),
        .. EveryLease(), .. EveryChat(), .. EveryInstructions(),
    ];
}
