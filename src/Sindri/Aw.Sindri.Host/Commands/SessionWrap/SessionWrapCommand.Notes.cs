using System.Globalization;
using System.Text;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure;

namespace Aw.Sindri.Host.Commands.SessionWrap;

/// <summary>What the wrap notes while its agent runs: in a file of the launch, because the terminal is the agent's (issue 6707).</summary>
internal sealed partial class SessionWrapCommand
{
    private readonly HashSet<string> _noted = new(StringComparer.Ordinal);   // since the last counted heartbeat: a long absence takes a line, not one per beat

    /// <summary>Appends one line to &lt;home&gt;/launch/wraps/&lt;launch&gt;.log. A file per launch, because wraps of other launches write at the same time. Never in launch/ends: a file there means that the agent has ended.</summary>
    private async Task Note(LaunchId launch, string line)
    {
        if (extras?.SindriHome is not { Length: > 0 } home || !_noted.Add(line))
        {
            return;
        }

        try
        {
            var folder = Path.Combine(home, "launch", "wraps");
            OwnerOnly.EnsureDirectory(folder);
            var text = string.Create(CultureInfo.InvariantCulture, $"{clock.GetUtcNow():yyyy-MM-dd'T'HH:mm:ss'Z'} {line}\n");
            await OwnerOnly.Append(Path.Combine(folder, $"{launch.Value}.log"), Encoding.UTF8.GetBytes(text), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a note that can't be written must not stop the heartbeats or the lease, and the terminal is not the place for it
        }
    }
}
