using System.ComponentModel;
using Aw.Redaction;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The terminal of a launch in Sindri's tmux server (issue 6168). The text is what an agent printed, so secrets are scrubbed first, on whole lines ('-J' joins the
/// ones tmux wrapped, which would otherwise split a token), and then <see cref="PreviewRules"/> drops control bytes and caps the size at 40 lines of 200.
/// </summary>
/// <param name="host">The tmux host.</param>
internal sealed class TmuxLaunchTerminal(TmuxSessionHost host) : ILaunchTerminal
{
    public async ValueTask<string?> Tail(LaunchId launch, CancellationToken cancellationToken)
    {
        try
        {
            var shown = await host.Capture(LaunchSessionName.For(launch), cancellationToken).ConfigureAwait(false);
            if (shown is null)
            {
                return null;
            }

            var lines = PreviewRules.Of(Redactor.Default.Scrub(shown).Text, dropped: false).Lines;
            return lines.Count == 0 ? null : string.Join('\n', lines);
        }
        catch (Win32Exception)
        {
            return null;   // no tmux on this machine
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;   // tmux did not answer in time: the session still ends
        }
    }
}
