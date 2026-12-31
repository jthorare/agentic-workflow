using System.Globalization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Host.Commands.SessionWrap;

/// <summary>What the wrap notes while its agent runs: in a file of the launch, because the terminal is the agent's (issue 6707).</summary>
internal sealed partial class SessionWrapCommand
{
    private readonly HashSet<string> _noted = new(StringComparer.Ordinal);   // since the last counted heartbeat: a long absence takes a line, not one per beat

    /// <summary>
    /// Appends one line to &lt;home&gt;/launch/wraps/&lt;launch&gt;.log. A file per launch, because wraps of other launches write at the same time. Never in launch/ends: a file there means that the agent has ended.
    /// Where that folder takes no write, the line goes to &lt;home&gt;/launches/&lt;launch&gt;.wrap.log, which a wrap with a read-only home can still reach.
    /// </summary>
    private async Task Note(LaunchId launch, string line)
    {
        if (extras?.SindriHome is not { Length: > 0 } home || !_noted.Add(line))
        {
            return;
        }

        var text = string.Create(CultureInfo.InvariantCulture, $"{clock.GetUtcNow():yyyy-MM-dd'T'HH:mm:ss'Z'} {line}\n");
        if (!await TryAppend(Path.Combine(home, "launch", "wraps"), $"{launch.Value}.log", text).ConfigureAwait(false))
        {
            _ = await TryAppend(Path.Combine(home, LaunchFiles.Directory), LaunchFiles.WrapLogName(launch), text).ConfigureAwait(false);
        }
    }

    private static async Task<bool> TryAppend(string folder, string name, string text)
    {
        try
        {
            _ = Directory.CreateDirectory(folder);   // the home above it is owner-only
            await File.AppendAllTextAsync(Path.Combine(folder, name), text).ConfigureAwait(false);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a note that can't be written must not stop the heartbeats or the lease, and the terminal is not the place for it
            return false;
        }
    }
}
