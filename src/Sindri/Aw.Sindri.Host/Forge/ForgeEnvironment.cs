using Aw.Sindri.Core.Connections;

namespace Aw.Sindri.Host.Forge;

/// <summary>
/// The forge's environment with the connected GitHub row behind its default credential (first-run spec decision 14, the lead's pick for a device-flow connect): when `workflow.forge.credential` is unset the
/// github adapter reads AW_FORGE_TOKEN, and when that variable is unset too this answers the token of the connected github connection (<see cref="IConnectionCredentials"/>). A set variable still wins,
/// and every other name reads the real environment. No `keychain:` scheme reaches the profile.
/// </summary>
internal static class ForgeEnvironment
{
    private const string DefaultVariable = "AW_FORGE_TOKEN";
    private static readonly TimeSpan _cacheTtl = TimeSpan.FromSeconds(30);

    /// <summary>Wraps the environment, caching non-empty connection tokens briefly so per-request GitHub calls do not re-read SQLite or spawn keychain/gh subprocesses.</summary>
    /// <param name="environment">The real environment.</param>
    /// <param name="credentials">The connected connections' tokens.</param>
    /// <param name="clock">The clock that bounds the token cache; defaults to <see cref="TimeProvider.System"/>.</param>
    /// <returns>The environment the forge adapter reads.</returns>
    internal static Func<string, string?> WithConnection(Func<string, string?> environment, IConnectionCredentials credentials, TimeProvider? clock = null)
    {
        var time = clock ?? TimeProvider.System;
        var gate = new Lock();
        (string Token, DateTimeOffset ExpiresAt)? cached = null;
        return name =>
        {
            if (environment(name) is { Length: > 0 } value)
            {
                return value;
            }

            if (!string.Equals(name, DefaultVariable, StringComparison.Ordinal))
            {
                return environment(name);
            }

            var now = time.GetUtcNow();
            lock (gate)
            {
                if (cached is { } hit && now < hit.ExpiresAt)
                {
                    return hit.Token;
                }
            }

            var token = credentials.TokenFor("github", profilePointer: null);
            if (token is { Length: > 0 })
            {
                lock (gate)
                {
                    cached = (token, now + _cacheTtl);
                }
            }

            return token;
        };
    }
}
