namespace Aw.Scrub;

/// <summary>Runs git in a folder. The caller owns the process: an argument list (never a shell string), stdin closed, no credential prompt, English messages and a time bound.</summary>
/// <param name="repository">The folder git runs in ('git -C').</param>
/// <param name="arguments">Git's arguments.</param>
/// <param name="cancellationToken">Cancels the call.</param>
/// <returns>How it ended.</returns>
public delegate Task<ScrubGitRun> ScrubGitRunner(string repository, string[] arguments, CancellationToken cancellationToken);
