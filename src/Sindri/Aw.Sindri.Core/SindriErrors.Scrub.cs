using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-SCRUB-002: 'scrub --staged' found likely secrets in the added lines (exit 1, which the pre-commit hook turns into a refused commit).</summary>
    public static readonly ErrorDefinition ScrubStagedSecrets = new("SND-SCRUB-002", ErrorKind.Invalid, "Staged changes contain likely secrets");

    /// <summary>SND-SCRUB-003: a pre-commit hook that is not Sindri's is already installed, or core.hooksPath points at a directory Sindri did not create.</summary>
    public static readonly ErrorDefinition ScrubForeignHook = new("SND-SCRUB-003", ErrorKind.Conflict, "A different pre-commit hook is already installed");

    /// <summary>SND-SCRUB-004: 'scrub --staged' or '--install-pre-commit' ran outside a git repo.</summary>
    public static readonly ErrorDefinition ScrubNotARepo = new("SND-SCRUB-004", ErrorKind.Invalid, "Not a git repository");

    /// <summary>SND-SCRUB-005: 'git diff --cached' failed, so the staged changes could not be scanned.</summary>
    public static readonly ErrorDefinition ScrubGitFailed = new("SND-SCRUB-005", ErrorKind.Unavailable, "git diff --cached failed");

    /// <summary>SND-SCRUB-007: 'scrub --pushed' found likely secrets in the commits a push would send (exit 1, which the sandbox's pre-push hook turns into a refused push).</summary>
    public static readonly ErrorDefinition ScrubPushedSecrets = new("SND-SCRUB-007", ErrorKind.Invalid, "The pushed commits contain likely secrets");

    /// <summary>SND-SCRUB-008: 'scrub --pushed' could not read the pushed commits or one of their diffs, so they were not scanned and must not be pushed.</summary>
    public static readonly ErrorDefinition ScrubPushUnreadable = new("SND-SCRUB-008", ErrorKind.Unavailable, "The pushed commits can't be read, so they were not scanned");
}
