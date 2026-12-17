using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The tmux buffer of one paste (boards spec PR 4): 'sindri-paste-&lt;12 hex digits&gt;', one random name per paste, and the only buffer shape the allowlist takes.</summary>
[Lane(TestLane.Unit)]
public sealed class TmuxPasteBufferTests
{
    [Fact]
    public void Two_random_numbers_give_two_names_and_only_the_low_48_bits_count()
    {
        Assert.Equal("sindri-paste-00000000002a", TmuxPasteBuffer.Name(42));
        Assert.Equal("sindri-paste-ffffffffffff", TmuxPasteBuffer.Name(ulong.MaxValue));
        Assert.NotEqual(TmuxPasteBuffer.Name(1), TmuxPasteBuffer.Name(2), StringComparer.Ordinal);
    }

    [Fact]
    public void The_name_is_the_prefix_and_12_lower_case_hex_digits_and_passes_both_allowlists()
    {
        var name = TmuxPasteBuffer.Name(0x1234_5678_9ABC);

        Assert.Matches("^sindri-paste-[0-9a-f]{12}$", name);
        Assert.True(TmuxPasteBuffer.IsName(name));
        foreach (var list in new[] { TmuxList.Foreign, TmuxList.Launch })
        {
            Assert.True(TmuxAllowlist.Check(list, ["load-buffer", "-b", name, "-"]).IsSuccess);
            Assert.True(TmuxAllowlist.Check(list, ["paste-buffer", "-p", "-d", "-b", name, "-t", "%1"]).IsSuccess);
            Assert.True(TmuxAllowlist.Check(list, ["delete-buffer", "-b", name]).IsSuccess);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sindri-paste")]
    [InlineData("sindri-paste-")]
    [InlineData("sindri-paste-0123456789AB")]
    [InlineData("sindri-paste-0123456789abc")]
    [InlineData("sindri-paste-0123456789ab\n")]
    [InlineData("other-0123456789ab")]
    public void Any_other_name_is_not_a_pane_buffer(string? name) =>
        Assert.False(TmuxPasteBuffer.IsName(name));
}
