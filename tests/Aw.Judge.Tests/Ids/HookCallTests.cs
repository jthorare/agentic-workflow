using Aw.Judge.Core.Ids;
using Aw.Kernel.Testing;

namespace Aw.Judge.Tests.Ids;

// AW_HOOK_CALL's shape (issue 4256): '<session id>:<pid>:<t0>', t0 in seconds with an optional fraction (bash's EPOCHREALTIME).
[Lane(TestLane.Unit)]
public sealed class HookCallTests
{
    [Theory]
    [InlineData("s-1:4242:1795510634")]
    [InlineData("0b6e3f1c-2a4d-4c8e-9f10-3a5b7c9d1e2f:98765:1795510634.123456")]
    [InlineData("_nosid:1:0")]
    public void A_well_formed_hook_call_is_accepted(string value)
    {
        Assert.True(HookCall.TryFrom(value, out var call));
        Assert.Equal(value, call.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("s-1")]
    [InlineData("s-1:4242")]
    [InlineData("s-1:4242:1795510634:extra")]
    [InlineData("s-1:0:1795510634")]
    [InlineData("s-1:pid:1795510634")]
    [InlineData("s-1:4242:soon")]
    [InlineData("s-1:4242:1795510634,5")]
    [InlineData(":4242:1795510634")]
    [InlineData("s 1:4242:1795510634")]
    [InlineData("s-1:4242:1795510634\n")]
    [InlineData("run git push --force:4242:1795510634")]
    public void A_malformed_hook_call_is_refused(string value) =>
        Assert.False(HookCall.TryFrom(value, out _));

    [Fact]
    public void A_session_id_longer_than_128_characters_is_refused() =>
        Assert.False(HookCall.TryFrom(new string('a', 129) + ":1:0", out _));
}
