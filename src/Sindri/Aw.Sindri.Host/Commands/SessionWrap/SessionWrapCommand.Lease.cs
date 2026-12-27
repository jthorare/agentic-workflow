using System.Globalization;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Host.Commands.SessionWrap;

/// <summary>The heartbeats, and the end of an agent whose heartbeats nobody answers.</summary>
internal sealed partial class SessionWrapCommand
{
    private bool _refusalSaid;

    private async Task Beats(LaunchId launch, LaunchSecret proof, Action end, CancellationToken token)
    {
        var lease = new WrapLease(clock);
        try
        {
            while (!token.IsCancellationRequested)
            {
                // why: a control plane that answers is somebody who can see and stop the agent, even when it refuses the beat
                var beat = await Beat(launch, proof, token).ConfigureAwait(false);
                if (extras?.Confined is not true && lease.Expired(beat || await ServeAnswers(token).ConfigureAwait(false)))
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
            var counted = sent.IsSuccess || LaunchSessionEvents.IsPatternTimeout(sent.Error);
            if (!counted && !_refusalSaid)
            {
                _refusalSaid = true;   // once: the first words before "the agent is ended"
                await Say($"heartbeat refused: {sent.Error.Message}").ConfigureAwait(false);
            }

            return counted;
        }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            await Say($"heartbeat failed: {e.Message}").ConfigureAwait(false);   // the next one tries again; the agent and its exit report go on
            return false;
        }
    }

    private async Task<bool> ServeAnswers(CancellationToken token)
    {
        using var limit = new CancellationTokenSource(LaunchRules.HeartbeatEvery, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        try
        {
            return await calls.ServeAnswers(either.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            await Say($"the control plane was not reached: {e.Message}").ConfigureAwait(false);
            return false;
        }
    }

    /// <summary>Ends an agent nobody watches. The end is written down first: the control plane can't be told, and reads it from the launch folder.</summary>
    private async Task EndUnsupervised(LaunchId launch, Action end)
    {
        _unsupervised = true;
        try
        {
            await Say(string.Create(CultureInfo.InvariantCulture, $"no Sindri answered for {LaunchRules.Lease.TotalMinutes:0} minutes: the agent is ended")).ConfigureAwait(false);
            await WriteEnd(launch, LaunchEndFile.Unsupervised).ConfigureAwait(false);
        }
        finally
        {
            end();   // disposes the child: the agent's tree is killed and Exited completes with 137
        }
    }

    /// <summary>Writes an end that the control plane can't be told to the launch folder, where it reads it.</summary>
    private async Task WriteEnd(LaunchId launch, string end)
    {
        if (extras?.SindriHome is not { Length: > 0 } home)
        {
            return;
        }

        var file = LaunchEndFile.PathFor(home, launch);
        try
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);   // why: the path has a folder
            await File.WriteAllTextAsync(file, end).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await Say($"the end could not be written to {file}: {e.Message}").ConfigureAwait(false);
        }
    }

    /// <summary>Writes one line of wrap's own. A terminal that is gone must not stop the heartbeats or the lease.</summary>
    private async Task Say(string line)
    {
        try
        {
            await errors.WriteLineAsync(line).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // nobody is left to read it
        }
    }
}
