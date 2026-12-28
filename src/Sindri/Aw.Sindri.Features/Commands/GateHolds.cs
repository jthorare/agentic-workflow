using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Commands;

/// <summary>The log line for a command that held the command gate longer than a waiting command waits (issue 5975): serve.log then names what the SND-API-009 answers of that time waited for.</summary>
internal static partial class GateHolds
{
    /// <summary>Logs the hold when it was longer than <see cref="CommandGateLock.Limit"/>.</summary>
    /// <param name="logger">The gate's logger, or null where a composition has none.</param>
    /// <param name="command">The command record's name.</param>
    /// <param name="held">How long the command held the gate.</param>
    internal static void Report(ILogger? logger, string command, TimeSpan held)
    {
        if (logger is not null && held > CommandGateLock.Limit)
        {
            Held(logger, command, (long)held.TotalSeconds);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Command} held the command gate for {Seconds} s: a command that waited for it longer than 5 s got SND-API-009")]
    private static partial void Held(ILogger logger, string command, long seconds);
}
