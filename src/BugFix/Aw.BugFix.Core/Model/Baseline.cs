namespace Aw.BugFix.Core.Model;

/// <summary>The failing run on the unfixed code; every candidate starts from <see cref="Commit"/>.</summary>
/// <param name="Evidence">The run record's full path.</param>
/// <param name="Commit">The commit the run executed against.</param>
/// <param name="RedBase">The commit the red was cut from (--red-base, resolved when it was given); null when none was given or the state file is older than the option: the red then starts where it left main.</param>
public sealed record Baseline(string Evidence, string Commit, string? RedBase = null)
{
    /// <summary>Gets the failure lines of the run the bug was first reproduced with, kept by recover (whose <see cref="Evidence"/> is the new red run) so judge sees both; null when never recovered.</summary>
    public string? OriginalFailure { get; init; }
}
