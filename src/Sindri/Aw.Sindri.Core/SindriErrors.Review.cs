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

    /// <summary>SND-REVIEW-007: a review route before 'review.login' is set.</summary>
    public static readonly ErrorDefinition ReviewNoLogin = new("SND-REVIEW-007", ErrorKind.Conflict, "Set your GitHub login on the Reviews tab first.");

    /// <summary>SND-REVIEW-008: the Reviews tab has no GitHub connection and no profile token to read with.</summary>
    public static readonly ErrorDefinition ReviewNoConnection = new("SND-REVIEW-008", ErrorKind.Conflict, "Connect GitHub");

    /// <summary>SND-REVIEW-009: the GitHub connection needs sign-in again (or GitHub refused its token).</summary>
    public static readonly ErrorDefinition ReviewSignInAgain = new("SND-REVIEW-009", ErrorKind.Conflict, "Sign in to GitHub again");

    /// <summary>SND-REVIEW-011: posting a review when the PR's head moved since the page was read (PR review page spec §8.3).</summary>
    public static readonly ErrorDefinition ReviewHeadMoved = new("SND-REVIEW-011", ErrorKind.Conflict, "The PR's head moved since you read it");

    /// <summary>SND-REVIEW-012: posting a review with no 'review.credential' set (PR review page spec §9).</summary>
    public static readonly ErrorDefinition ReviewNoCredential = new("SND-REVIEW-012", ErrorKind.Conflict, "Set review.credential to your own GitHub token to post from Sindri.");

    /// <summary>SND-REVIEW-404: a review route for a PR the forge does not have.</summary>
    public static readonly ErrorDefinition ReviewPrNotFound = new("SND-REVIEW-404", ErrorKind.NotFound, "PR not found");

    /// <summary>SND-REVIEW-503: offline, and the PR is not cached yet.</summary>
    public static readonly ErrorDefinition ReviewOfflineUncached = new("SND-REVIEW-503", ErrorKind.Unavailable, "Offline, and this PR isn't cached yet");
}
