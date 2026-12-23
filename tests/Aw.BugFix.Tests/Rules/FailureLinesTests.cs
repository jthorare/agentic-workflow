using Aw.BugFix.Core.Rules;
using Aw.Kernel.Testing;

namespace Aw.BugFix.Tests.Rules;

/// <summary>What recover counts as the same failure.</summary>
[Lane(TestLane.Unit)]
public sealed class FailureLinesTests
{
    [Fact]
    public void Checkout_paths_timings_and_order_do_not_make_another_failure() =>
        Assert.True(FailureLines.Same(
            "FAIL b (12 ms)\nError at /private/var/x/a1/src/app.ts\nran in 3.2s\n", "/private/var/x/a1",
            "Error at /var/y/red/src/app.ts\r\nran in 7 ms\r\nFAIL b (1.5 s)\r\n", "/var/y/red"));

    [Theory]
    [InlineData("expected 1 cookie", "Error: Cannot find module 'left-pad'")]
    [InlineData("checking", "checking\nbash: jest: command not found")]
    [InlineData("expected 1", "expected 2")]
    [InlineData("expected a wait of 5 s", "expected a wait of 9 s")]
    [InlineData("FAIL: cookie dropped", "./tools/probe: No such file or directory\nFAIL: cookie dropped")]
    public void Another_message_is_another_failure(string before, string after) =>
        Assert.False(FailureLines.Same(before, "/a", after, "/b"));
}
