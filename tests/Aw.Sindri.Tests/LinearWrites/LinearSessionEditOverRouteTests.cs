using Aw.Context.Core.Sync;
using Aw.Context.Core.Trust;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.LinearWrites.LinearSessionEditRouteTests;

namespace Aw.Sindri.Tests.LinearWrites;

/// <summary>What 'linear edit --over' and the Linear text under a conflict must never do (#6175): replace a text that was not shown, or print a part nobody was shown.</summary>
public sealed class LinearSessionEditOverRouteTests
{
    private const string SecretTail = "0123456789abcdefghij0123456789ABCDEF";

    // Linear changed after the text was shown; the second case has the store synced too, so the stored copy would match Linear
    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("Cap it at 5 tries.", "Words from a later edit.")]
    [InlineData("Words from a later edit.", "Words from a later edit.")]
    public async Task A_sessions_linear_edit_over_a_text_linear_has_changed_again_shows_the_new_text_and_sends_nothing(string stored, string live)
    {
        var shown = Writes(Title, "Words from the first edit.", Updated.AddMinutes(1));
        await using var first = await Start(shown, TestContext.Current.CancellationToken, "Cap it at 5 tries.");
        var (_, _, stderr) = await EditAsSession(first, "--description", "New words", TestContext.Current.CancellationToken);
        var writes = Writes(Title, live, Updated.AddMinutes(5));
        await using var host = await Start(writes, TestContext.Current.CancellationToken, stored);

        var (code, _, again) = await EditAsSession(host, "--description", "New words", TestContext.Current.CancellationToken, "--over", Over(stderr));

        Assert.Equal(1, code);
        Assert.StartsWith("SND-LINEAR-409 ENG-12: nothing was sent; --over doesn't confirm the text Linear has now", again, StringComparison.Ordinal);
        Assert.DoesNotContain("changed in Linear at", again, StringComparison.Ordinal);
        Assert.Contains(UntrustedFence.Wrap("sindri:linear", author: null, live), again, StringComparison.Ordinal);
        Assert.NotEqual(Over(stderr), Over(again), StringComparer.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_sessions_linear_edit_over_the_text_it_was_shown_reaches_linear()
    {
        var writes = Writes(Title, "Words from a later edit.", Updated.AddMinutes(5));
        await using var host = await Start(writes, TestContext.Current.CancellationToken, "Cap it at 5 tries.");
        var (_, _, stderr) = await EditAsSession(host, "--description", "New words", TestContext.Current.CancellationToken);
        await ViewScenarios.CatchUp(host, TestContext.Current.CancellationToken);   // why: no projector runs here, and the second edit reads after the first one's events

        var again = await EditAsSession(host, "--description", "New words", TestContext.Current.CancellationToken, "--over", Over(stderr));

        Assert.Equal((0, "edited ENG-12\n", string.Empty), again);
        var change = Assert.Single(writes.Calls, static c => c.Method == "Change").Change!;   // why: the fake records the fields of every Change
        Assert.Equal("New words", change.Description.Value);
    }

    // a token the copy marks, one the clean finds only after it drops a comment, one inside a link address and a quoted one inside a comment: the last two leave no mark
    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("Key {0} here.", "ghp_")]
    [InlineData("Key {0} here.", "ghp_<!-- x -->")]
    [InlineData("See [the board](https://example.com/?token={0}).", "ghp_")]
    [InlineData("Cap it. <!-- dbPassword: \"{0}\" -->", "")]
    public async Task A_sessions_linear_edit_of_a_description_with_a_secret_prints_no_text_and_no_code(string shape, string prefix)
    {
        var description = shape.Replace("{0}", prefix + SecretTail, StringComparison.Ordinal);
        var writes = Writes(Title, description);
        await using var host = await Start(writes, TestContext.Current.CancellationToken, description);

        var (code, _, stderr) = await EditAsSession(host, "--description", "New words", TestContext.Current.CancellationToken);

        Assert.Equal(1, code);
        Assert.Contains("edit it in Linear", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretTail, stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("--over", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    // a record the scrubber withheld is stored with its key as the title, so a title edit alone holds no marker
    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_sessions_linear_edit_of_a_withheld_title_prints_no_text_and_no_code()
    {
        var writes = Writes("Words nobody was shown", "Cap it.");
        await using var host = await Start(writes, TestContext.Current.CancellationToken, RecordBatches.WithheldComment, "linear:issue/" + Issue);

        var (code, _, stderr) = await EditAsSession(host, "--title", "New title", TestContext.Current.CancellationToken);

        Assert.Equal(1, code);
        Assert.Contains("edit it in Linear", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("Words nobody was shown", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("--over", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }
}
