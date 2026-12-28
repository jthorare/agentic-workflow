using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>From a model family to a model id (L21): the lists here are made up, and Sindri holds no id.</summary>
[Lane(TestLane.Unit)]
public sealed class FamilyModelTests
{
    private static string? Newest(string? family, params string[] slugs) =>
        FamilyModel.Newest([.. slugs.Select(static s => new ModelFacts(s, s, ModelSource.Discovered))], family)?.Slug;

    [Theory]
    [InlineData("neon", "gemini-9-neon-high", "gemini-8-neon-high", "gemini-9-neon-high", "gemini-9-neon-low")]
    [InlineData("neon", "gemini-10-neon-low", "gemini-9-neon-high", "gemini-10-neon-low")]
    [InlineData("opus", "claude-opus-9-10", "claude-opus-9-9", "claude-opus-9-10")]
    [InlineData("opus", "claude-opus-9-2", "claude-opus-9-1-20290805", "claude-opus-9-2")]
    [InlineData("opus", "opus", "haiku", "sonnet", "opus")]
    public void Newest_of_the_family_is_taken(string family, string expected, params string[] slugs) => Assert.Equal(expected, Newest(family, slugs));

    [Theory]
    [InlineData("x-9-astra", "x-9-astra-medium", "x-9-astra", "x-9-astra-xhigh")]
    [InlineData("x-9-astra-medium", "x-9-astra-low", "x-9-astra-medium", "x-9-astra-xhigh")]
    public void Without_high_the_plain_one_then_the_next_lower_is_taken(string expected, params string[] slugs) => Assert.Equal(expected, Newest("astra", slugs));

    [Fact]
    public void The_orchestrator_and_other_families_in_the_same_list_are_left_out() =>
        Assert.Equal("gemini-8-neon-medium", Newest("neon", "gemini-99-orchestrator-neon", "claude-opus-99-high", "gemini-8-neon-medium"));

    [Theory]
    [InlineData("astra")]
    [InlineData(null)]
    public void A_family_that_is_not_listed_gives_none(string? family) => Assert.Null(Newest(family, "gemini-9-neon-high", "claude-opus-9"));
}
