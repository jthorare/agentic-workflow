using System.Diagnostics;
using Aw.CodeIndex.Core;
using Aw.Kernel;

namespace Aw.CodeIndex.Infrastructure.Snapshot;

/// <summary>Runs one short git command through <see cref="CleanGit"/> and reads its whole standard output; standard error is drained and dropped.</summary>
internal static class GitProcess
{
    /// <summary>Runs git in a checkout.</summary>
    /// <param name="repo">The checkout.</param>
    /// <param name="timeout">How long git may run before it is stopped.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <param name="args">The verb and its arguments.</param>
    /// <returns>The exit code and standard output; SND-CODEIDX-002 when the folder is missing, git does not start or runs past the timeout.</returns>
    internal static async ValueTask<Result<(int Exit, string Stdout)>> Run(string repo, TimeSpan timeout, CancellationToken cancellationToken, params string[] args)
    {
        if (!Directory.Exists(repo))
        {
            return CodeIndexErrors.RepoNotFound.With("the repo path does not exist");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        Process? git = null;
        try
        {
            git = Process.Start(CleanGit.Prepare(repo, redirectInput: false, args));
            if (git is null)
            {
                return CodeIndexErrors.RepoNotFound.With("git did not start");
            }

            var stdout = git.StandardOutput.ReadToEndAsync(limit.Token);
            var stderr = git.StandardError.BaseStream.CopyToAsync(Stream.Null, limit.Token);
            await git.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            var text = await stdout.ConfigureAwait(false);
            await stderr.ConfigureAwait(false);
            return (git.ExitCode, text);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Stop(git);
            return CodeIndexErrors.RepoNotFound.With($"git {args[0]} did not finish in time");
        }
        finally
        {
            git?.Dispose();
        }
    }

    private static void Stop(Process? git)
    {
        try
        {
            if (git is { HasExited: false })
            {
                git.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // it exited between the check and the kill
        }
    }
}
