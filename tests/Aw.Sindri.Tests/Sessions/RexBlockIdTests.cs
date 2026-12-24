using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The one check a Rex id passes before it reaches a command line or a state file (boards spec D6): ^[A-Za-z0-9][A-Za-z0-9_.:-]{0,127}$ and no '..'.</summary>
public sealed class RexBlockIdTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("a")]
    [InlineData("blk_01.ab:c-d")]
    [InlineData("0")]
    [InlineData("sess-1234.5678:blk")]
    [InlineData("block:01a285c6-dc87-7b00-937d-435834b3d14d")]
    public void A_well_formed_id_passes(string id) => Assert.True(RexBlockId.IsValid(id));

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("-S")]
    [InlineData("-C")]
    [InlineData("-e")]
    [InlineData(".hidden")]
    [InlineData("a..b")]
    [InlineData("../x")]
    [InlineData("has space")]
    [InlineData("semi;colon")]
    [InlineData("new\nline")]
    [InlineData("tab\t")]
    [InlineData("\u00e9clair")]
    public void A_flag_a_path_or_odd_text_is_refused(string id) => Assert.False(RexBlockId.IsValid(id));

    [Fact, Trait("Lane", "unit")]
    public void Length_is_capped_at_128_and_null_is_refused()
    {
        Assert.True(RexBlockId.IsValid(new string('a', 128)));
        Assert.False(RexBlockId.IsValid(new string('a', 129)));
        Assert.False(RexBlockId.IsValid(null));
    }
}
