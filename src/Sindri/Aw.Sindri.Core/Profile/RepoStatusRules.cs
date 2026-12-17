namespace Aw.Sindri.Core.Profile;

/// <summary>The pure half of 'repo status': the one-line nudge and the plain text.</summary>
public static class RepoStatusRules
{
    /// <summary>The SessionStart nudge: one line when the repo is not onboarded, else empty. Silent before any approval, so a user who never set up a profile isn't nagged in every repo.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The line, or an empty string.</returns>
    public static string NudgeLine(RepoStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        if (status.State != RepoState.NotOnboarded)
        {
            return string.Empty;
        }

        // A repo the profile doesn't name needs 'repo add' with its top level: 'repo onboard' refuses that folder (SND-SETUP-004).
        return status.Name is { } name
            ? $"sindri: {name} is not onboarded yet; run: sindri repo onboard"
            : $"sindri: {BaseName(status.Path)} is not in the Sindri profile (no secret scan or index); run: sindri repo add {ShellWord(status.Path ?? string.Empty)}";
    }

    /// <summary>The path as one shell word: as it is when it holds only safe characters, else in single quotes.</summary>
    private static string ShellWord(string path) =>
        path.Length > 0 && path.All(static c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '_' or '-' or '+' or '@' or ':' or ',')
            ? path
            : $"'{path.Replace("'", "'\\''", StringComparison.Ordinal)}'";

    private static string BaseName(string? path)
    {
        var trimmed = (path ?? string.Empty).TrimEnd('/');
        return trimmed[(trimmed.LastIndexOf('/') + 1)..];
    }

    /// <summary>The plain 'repo status' line.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The text, no trailing newline.</returns>
    public static string Text(RepoStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        return status.State switch
        {
            RepoState.Onboarded => $"{status.Name} is onboarded.",
            RepoState.OutsideGit => "Not inside a git repo.",
            RepoState.NotOnboarded => NudgeLine(status),
            RepoState.NoApprovedProfile => "No profile yet: sindri profile init, then sindri repo add <path>.",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status.State, "Not a repo state"),
        };
    }

    /// <summary>The exit code of the plain verb: 0 onboarded, 1 anything else.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The code.</returns>
    public static int ExitCode(RepoStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        return status.State == RepoState.Onboarded ? 0 : 1;
    }
}
