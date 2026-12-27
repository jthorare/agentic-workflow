using Aw.Kernel;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Forge;

/// <summary>
/// Resolves the active forge configuration: the approved profile's 'workflow.forge' block when it names an adapter,
/// else GitHub on 'github.com' when a 'github' connection exists in <see cref="IConnectionStore"/>, else null.
/// When no approved profile exists, returns null without consulting connections.
/// Caches the connection-presence check for a short window to avoid repeating SQLite reads on hot paths; errors are never cached.
/// </summary>
/// <param name="approved">The approved profile.</param>
/// <param name="connections">The connection store, or null when no fallback store is wired.</param>
/// <param name="clock">The clock that bounds the connection-presence cache.</param>
public sealed class EffectiveForge(IApprovedProfile approved, IConnectionStore? connections, TimeProvider clock)
{
    private static readonly ForgeSettings _connectedGitHub = new(Adapter: "github", Hosts: ["github.com"]);
    private static readonly TimeSpan _cacheTtl = TimeSpan.FromSeconds(30);

    private readonly Lock _gate = new();
    private (bool HasGitHub, DateTimeOffset ExpiresAt)? _cached;

    /// <summary>True for the settings <see cref="Current"/> takes from the 'github' connection, not from the profile.</summary>
    /// <param name="forge">Settings <see cref="Current"/> returned.</param>
    /// <returns>True when the profile names no adapter.</returns>
    public static bool IsConnectedGitHub(ForgeSettings forge) => ReferenceEquals(forge, _connectedGitHub);

    /// <summary>Returns the effective forge settings, or null when no forge is configured.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The effective forge settings, null when unconfigured, or the profile/connection store error.</returns>
    public async ValueTask<Result<ForgeSettings?>> Current(CancellationToken cancellationToken)
    {
        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return latest.Error;
        }

        if (latest.Value is null)
        {
            return Results.Success<ForgeSettings?>(value: null);
        }

        if (latest.Value.Profile.Workflow?.Forge is { Adapter: not null } configured)
        {
            return Results.Success<ForgeSettings?>(configured);
        }

        var hasGitHub = await HasGitHubConnection(cancellationToken).ConfigureAwait(false);
        return hasGitHub.IsError
            ? hasGitHub.Error
            : Results.Success(hasGitHub.Value ? _connectedGitHub : null);
    }

    private async ValueTask<Result<bool>> HasGitHubConnection(CancellationToken cancellationToken)
    {
        if (connections is null)
        {
            return false;
        }

        var now = clock.GetUtcNow();
        lock (_gate)
        {
            if (_cached is { } cached && now < cached.ExpiresAt)
            {
                return cached.HasGitHub;
            }
        }

        var listed = await connections.List(cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var hasGitHub = listed.Value.Any(static c => string.Equals(c.Preset, "github", StringComparison.Ordinal));
        lock (_gate)
        {
            _cached = (hasGitHub, now + _cacheTtl);
        }

        return hasGitHub;
    }
}
