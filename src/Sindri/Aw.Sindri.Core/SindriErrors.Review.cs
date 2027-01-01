using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-REVIEW-001: a bad 'review' key: a login, panel, glob or regex, a duplicate id, an unknown 'settings' or 'extends', a cycle, 'when: []', a 'need' with other than one key (PR review page spec §9).</summary>
    public static readonly ErrorDefinition ReviewInvalid = new("SND-REVIEW-001", ErrorKind.Invalid, "A 'review' profile key is invalid");

    /// <summary>SND-REVIEW-002: a 'review.projects[].project' that is not on the Projects page.</summary>
    public static readonly ErrorDefinition ReviewProjectUnknown = new("SND-REVIEW-002", ErrorKind.Invalid, "That project is not on the Projects page");

    /// <summary>SND-REVIEW-003: a 'command:' need, which waits for the sandbox.</summary>
    public static readonly ErrorDefinition ReviewCommandCheck = new("SND-REVIEW-003", ErrorKind.Invalid, "Command checks wait for the sandbox");

    /// <summary>SND-REVIEW-004: a review route for a repo Sindri doesn't sync (PR review page spec §9).</summary>
    public static readonly ErrorDefinition ReviewNotSynced = new("SND-REVIEW-004", ErrorKind.Conflict, "Sindri doesn't sync that repo");

    /// <summary>SND-REVIEW-005: a 'review.projects[].repos' entry that 'context.sources.github.repos' does not sync.</summary>
    public static readonly ErrorDefinition ReviewRepoUnsynced = new("SND-REVIEW-005", ErrorKind.Invalid, "Sindri doesn't sync that repo");

    /// <summary>SND-REVIEW-006: a fix task's item was created but its thread wasn't posted.</summary>
    public static readonly ErrorDefinition ReviewFixNotPosted = new("SND-REVIEW-006", ErrorKind.Unavailable, "The fix task's item was created but its thread wasn't posted");

    /// <summary>SND-REVIEW-010: a finding wasn't posted on its line.</summary>
    public static readonly ErrorDefinition ReviewCommentNotPosted = new("SND-REVIEW-010", ErrorKind.Conflict, "The comment wasn't posted");

    /// <summary>SND-REVIEW-011: a review submission targeted a commit that is no longer the pull request's head.</summary>
    public static readonly ErrorDefinition ReviewHeadMoved = new("SND-REVIEW-011", ErrorKind.Conflict, "The pull request has newer commits");

    /// <summary>SND-REVIEW-012: a review submission had an invalid head SHA, verdict, or empty body where one is required.</summary>
    public static readonly ErrorDefinition ReviewSubmitInvalid = new("SND-REVIEW-012", ErrorKind.Invalid, "The review submission is invalid");

    /// <summary>SND-REVIEW-013: a review submission's body held text that looks like a secret.</summary>
    public static readonly ErrorDefinition ReviewSecretRefused = new(
        "SND-REVIEW-013",
        ErrorKind.Invalid,
        "The review text holds something that looks like a secret");

    /// <summary>SND-REVIEW-014: the forge rejected the review submission (for example, approving your own pull request).</summary>
    public static readonly ErrorDefinition ReviewRejected = new("SND-REVIEW-014", ErrorKind.Conflict, "GitHub refused the review");

    /// <summary>SND-REVIEW-015: the forge did not answer the review submission, so it may or may not have landed.</summary>
    public static readonly ErrorDefinition ReviewSubmitUnavailable = new(
        "SND-REVIEW-015",
        ErrorKind.Unavailable,
        "GitHub did not answer the review submission");

    /// <summary>SND-REVIEW-016: the forge refused to run failed checks again.</summary>
    public static readonly ErrorDefinition ReviewChecksNotRerun = new("SND-REVIEW-016", ErrorKind.Conflict, "The checks weren't run again");

    /// <summary>SND-REVIEW-007: a review route before 'review.login' is set.</summary>
    public static readonly ErrorDefinition ReviewNoLogin = new("SND-REVIEW-007", ErrorKind.Conflict, "Set your GitHub login on the Reviews tab first.");

    /// <summary>SND-REVIEW-008: the Reviews tab has no GitHub connection and no profile token to read with.</summary>
    public static readonly ErrorDefinition ReviewNoConnection = new("SND-REVIEW-008", ErrorKind.Conflict, "Connect GitHub");

    /// <summary>SND-REVIEW-009: the GitHub connection needs sign-in again (or GitHub refused its token).</summary>
    public static readonly ErrorDefinition ReviewSignInAgain = new("SND-REVIEW-009", ErrorKind.Conflict, "Sign in to GitHub again");

    /// <summary>SND-REVIEW-404: a review route for a PR the forge does not have.</summary>
    public static readonly ErrorDefinition ReviewPrNotFound = new("SND-REVIEW-404", ErrorKind.NotFound, "PR not found");

    /// <summary>SND-REVIEW-503: offline, and the PR is not cached yet.</summary>
    public static readonly ErrorDefinition ReviewOfflineUncached = new("SND-REVIEW-503", ErrorKind.Unavailable, "Offline, and this PR isn't cached yet");
}
