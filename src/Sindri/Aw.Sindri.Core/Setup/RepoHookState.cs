namespace Aw.Sindri.Core.Setup;

/// <summary>One onboarded repo's pre-commit hook, as the doctor's 'pre-commit:&lt;repo&gt;' line reports it.</summary>
/// <param name="Repo">The repo's name in the profile.</param>
/// <param name="Path">The repo's checkout.</param>
/// <param name="Kind">What the repo's pre-commit file is.</param>
public sealed record RepoHookState(string Repo, string Path, HookKind Kind)
{
    /// <summary>The line that marks the pre-push hook Sindri writes; a hook without it is the repo's own and is never changed.</summary>
    public const string PrePushMarker = "# aw-sindri pre-push guard (LN-LCH1)";

    /// <summary>The command a pre-push hook runs to scan the pushed commits for secrets.</summary>
    public const string PrePushScan = "sindri scrub --pushed";

    /// <summary>The repo has a pre-push hook of its own, so Sindri's push check is not installed in it.</summary>
    public bool OwnPrePush { get; init; }

    /// <summary>The repo's own pre-push hook runs <see cref="PrePushScan"/> on a line that is not a comment, so pushed commits are scanned for secrets.</summary>
    public bool OwnPrePushScans { get; init; }
}
