using System.Globalization;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Host.Commands.SessionWrap;

/// <summary>The heartbeats, and the end of an agent whose heartbeats nobody answers.</summary>
internal sealed partial class SessionWrapCommand
{
    private async Task Beats(LaunchId launch, LaunchSecret proof, Action end, CancellationToken token)
    {
        var lease = new WrapLease(clock);
        try
        {
            while (!token.IsCancellationRequested)
            {
                if (lease.Expired(await Beat(launch, proof, token).ConfigureAwait(false)))
                {
                    await EndUnsupervised(launch, end).ConfigureAwait(false);
                    return;
                }

                await Task.Delay(LaunchRules.HeartbeatEvery, clock, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // the agent exited
        }
    }

    /// <summary>Sends one heartbeat, waited for no longer than the time to the next one. One refused or unreachable heartbeat never stops the agent; only the lease does.</summary>
    /// <returns>Whether the control plane counted it.</returns>
    private async Task<bool> Beat(LaunchId launch, LaunchSecret proof, CancellationToken token)
    {
        using var limit = new CancellationTokenSource(LaunchRules.HeartbeatEvery, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        try
        {
            var sent = await calls.Heartbeat(launch, proof, _found, either.Token).ConfigureAwait(false);
            return sent.IsSuccess || LaunchSessionEvents.IsPatternTimeout(sent.Error);
        }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            await errors.WriteLineAsync($"heartbeat failed: {e.Message}").ConfigureAwait(false);   // the next one tries again; the agent and its exit report go on
            return false;
        }
    }

    /// <summary>Ends an agent nobody watches. The end is written down first: the control plane can't be told, and reads it from the launch folder.</summary>
    private async Task EndUnsupervised(LaunchId launch, Action end)
    {
        await errors.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"no heartbeat was answered for {LaunchRules.Lease.TotalMinutes:0} minutes: the agent is ended")).ConfigureAwait(false);
        if (extras?.LaunchDirectory is { Length: > 0 } directory)
        {
            var file = LaunchEndFile.PathFor(directory, launch);
            try
            {
                _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);   // why: the path has a folder
                await File.WriteAllTextAsync(file, LaunchEndFile.Unsupervised).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                await errors.WriteLineAsync($"the end could not be written to {file}: {e.Message}").ConfigureAwait(false);
            }
        }

        end();   // disposes the child: the agent's tree is killed and Exited completes with 137
    }
}
