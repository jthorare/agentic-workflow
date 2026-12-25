using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>A launch with no terminal to read.</summary>
internal sealed class NoTerminal : ILaunchTerminal
{
    public ValueTask<string?> Tail(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);
}
