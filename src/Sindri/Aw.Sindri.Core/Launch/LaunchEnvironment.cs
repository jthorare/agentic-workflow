namespace Aw.Sindri.Core.Launch;

/// <summary>What a launched agent Step's environment is given (line spec LN-LCH1). A Step keeps the owner's GitHub login, so it pushes as the owner; only Sindri's own tokens are blanked.</summary>
public static class LaunchEnvironment
{
    /// <summary>The variable naming the Step's worktree.</summary>
    public const string Worktree = "AW_SINDRI_WORKTREE";

    /// <summary>The tokens Sindri itself reads, which are not the Step's: the forge port's default credential variable, and the default variable of the owner's review posting token (PR review page spec §7.1; a custom 'review.credential: env:NAME' is passed to <see cref="Scrub"/>).</summary>
    public static IReadOnlyList<string> Credentials { get; } = ["AW_FORGE_TOKEN", "AW_REVIEW_GITHUB_TOKEN"];

    /// <summary>
    /// <paramref name="env"/> prepared for a Step: each of Sindri's token variables is set to the empty string (the host only adds variables to the session it starts, so a variable can't be removed)
    /// and <see cref="Worktree"/> names the Step's worktree.
    /// </summary>
    /// <param name="env">The variables the launch already sets.</param>
    /// <param name="worktree">The Step's worktree (the phase worktree, else its working directory).</param>
    /// <param name="extra">More token variables to empty (the variable a profile's 'review.credential: env:NAME' reads).</param>
    /// <returns>A new dictionary; <paramref name="env"/> is not changed.</returns>
    public static IReadOnlyDictionary<string, string> Scrub(IReadOnlyDictionary<string, string> env, string worktree, IEnumerable<string> extra)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(extra);
        Dictionary<string, string> scrubbed = new(env, StringComparer.Ordinal);
        foreach (var name in Credentials.Concat(extra))
        {
            scrubbed[name] = string.Empty;
        }

        scrubbed[Worktree] = worktree;
        return scrubbed;
    }
}
