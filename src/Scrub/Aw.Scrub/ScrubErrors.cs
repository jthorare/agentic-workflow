using Aw.Kernel;

namespace Aw.Scrub;

/// <summary>The error catalogue of the secret scan. docs/sindri/errors.md lists each code.</summary>
public static class ScrubErrors
{
    /// <summary>SND-SCRUB-002: 'scrub --staged' found likely secrets in the added lines (exit 1, which the pre-commit hook turns into a refused commit).</summary>
    public static readonly ErrorDefinition StagedSecrets = new("SND-SCRUB-002", ErrorKind.Invalid, "Staged changes contain likely secrets");

    /// <summary>SND-SCRUB-003: a pre-commit hook that is not Sindri's is already installed, or core.hooksPath points at a directory Sindri did not create.</summary>
    public static readonly ErrorDefinition ForeignHook = new("SND-SCRUB-003", ErrorKind.Conflict, "A different pre-commit hook is already installed");

    /// <summary>SND-SCRUB-004: 'scrub --staged' or '--install-pre-commit' ran outside a git repo.</summary>
    public static readonly ErrorDefinition NotARepo = new("SND-SCRUB-004", ErrorKind.Invalid, "Not a git repository");

    /// <summary>SND-SCRUB-005: 'git diff --cached' failed, so the staged changes could not be scanned.</summary>
    public static readonly ErrorDefinition GitFailed = new("SND-SCRUB-005", ErrorKind.Unavailable, "git diff --cached failed");

    /// <summary>SND-SCRUB-007: 'scrub --pushed' found likely secrets in the commits a push would send (exit 1, which the sandbox's pre-push hook turns into a refused push).</summary>
    public static readonly ErrorDefinition PushedSecrets = new("SND-SCRUB-007", ErrorKind.Invalid, "The pushed commits contain likely secrets");

    /// <summary>SND-SCRUB-008: 'scrub --pushed' could not read the pushed commits or one of their diffs, so they were not scanned and must not be pushed.</summary>
    public static readonly ErrorDefinition PushUnreadable =
        new("SND-SCRUB-008", ErrorKind.Unavailable, "The pushed commits can't be read, so they were not scanned");

    /// <summary>Gets every error of the scan.</summary>
    public static IReadOnlyList<ErrorDefinition> All { get; } = [StagedSecrets, ForeignHook, NotARepo, GitFailed, PushedSecrets, PushUnreadable];
}
