using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Tests.Profile;

/// <summary>The 'mcp:' block: the surface is compact or full, and an absent block keeps today's full listing.</summary>
[Lane(TestLane.Unit)]
public sealed class McpRulesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("compact")]
    [InlineData("full")]
    public void A_known_or_absent_surface_is_accepted(string? surface) => Assert.Null(McpRules.Check(new McpProfileSettings(surface)));

    [Theory]
    [InlineData("Compact")]
    [InlineData("tiny")]
    [InlineData("")]
    public void An_unknown_surface_names_mcp_surface(string surface)
    {
        var error = McpRules.Check(new McpProfileSettings(surface));
        Assert.NotNull(error);
        Assert.Equal("SND-PROFILE-002", error.Code);
        Assert.Contains("mcp.surface", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_an_explicit_compact_turns_the_compact_surface_on()
    {
        Assert.False(McpProfileSettings.IsCompact(null));
        Assert.False(McpProfileSettings.IsCompact(new McpProfileSettings()));
        Assert.False(McpProfileSettings.IsCompact(new McpProfileSettings("full")));
        Assert.True(McpProfileSettings.IsCompact(new McpProfileSettings("compact")));
    }

    [Fact]
    public void A_profile_with_an_unknown_mcp_surface_is_refused_through_ProfileRules()
    {
        var error = ProfileRules.Check(new SindriProfile(1, "thor", Mcp: new McpProfileSettings("tiny"))).Error;

        Assert.Equal("SND-PROFILE-002", error.Code);
        Assert.Contains("mcp.surface", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_profile_without_the_block_has_no_mcp_key_in_its_canonical_json_so_it_keeps_its_hash()
    {
        var plain = Encoding.UTF8.GetString(AwJson.Serialize(ProfileRules.Check(new SindriProfile(1, "thor")).Value, SliceHarness.Json));
        var compact = Encoding.UTF8.GetString(AwJson.Serialize(ProfileRules.Check(new SindriProfile(1, "thor", Mcp: new McpProfileSettings("compact"))).Value, SliceHarness.Json));

        Assert.DoesNotContain("\"mcp\"", plain, StringComparison.Ordinal);
        Assert.Contains("\"mcp\":{\"surface\":\"compact\"}", compact, StringComparison.Ordinal);
    }
}
