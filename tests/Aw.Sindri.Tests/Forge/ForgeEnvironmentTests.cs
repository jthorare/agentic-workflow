using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Host.Forge;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Forge;

/// <summary>A device-flow connect writes no credential (first-run spec decision 14): the connected github row backs the forge's default AW_FORGE_TOKEN, and a set variable still wins.</summary>
public sealed class ForgeEnvironmentTests
{
    private static readonly Credentials _connected = new("gho_connected");

    [Fact, Trait("Lane", "unit")]
    public void An_unset_forge_token_reads_the_connected_github_row()
        => Assert.Equal("gho_connected", ForgeEnvironment.WithConnection(static _ => null, _connected, new FakeTimeProvider(KnownInstants.Epoch))("AW_FORGE_TOKEN"));

    [Fact, Trait("Lane", "unit")]
    public void A_set_forge_token_wins_and_other_names_read_the_environment_alone()
    {
        var environment = ForgeEnvironment.WithConnection(static name => string.Equals(name, "AW_FORGE_TOKEN", StringComparison.Ordinal) ? "gho_env" : null, _connected, new FakeTimeProvider(KnownInstants.Epoch));

        Assert.Equal("gho_env", environment("AW_FORGE_TOKEN"));
        Assert.Null(environment("AW_STATE_DIR"));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_resolved_connection_token_is_cached_for_thirty_seconds_and_empty_lookups_are_not_cached()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var creds = new CountingCredentials(token: null);
        var environment = ForgeEnvironment.WithConnection(static _ => null, creds, clock);

        Assert.Null(environment("AW_FORGE_TOKEN"));
        Assert.Null(environment("AW_FORGE_TOKEN"));
        Assert.Equal(2, creds.Calls);

        creds.Token = "gho_cached";
        for (var i = 0; i < 50; i++)
        {
            Assert.Equal("gho_cached", environment("AW_FORGE_TOKEN"));
        }

        Assert.Equal(3, creds.Calls);

        clock.Advance(TimeSpan.FromSeconds(30));
        creds.Token = "gho_refreshed";
        Assert.Equal("gho_refreshed", environment("AW_FORGE_TOKEN"));
        Assert.Equal(4, creds.Calls);
    }

    private sealed class Credentials(string token) : IConnectionCredentials
    {
        public string? TokenFor(string preset, string? profilePointer) => string.Equals(preset, "github", StringComparison.Ordinal) ? token : null;

        public string? TokenOf(Connection connection) => null;
    }

    private sealed class CountingCredentials(string? token) : IConnectionCredentials
    {
        public int Calls { get; private set; }

        public string? Token { get; set; } = token;

        public string? TokenFor(string preset, string? profilePointer)
        {
            Calls++;
            return string.Equals(preset, "github", StringComparison.Ordinal) ? Token : null;
        }

        public string? TokenOf(Connection connection) => Token;
    }
}
