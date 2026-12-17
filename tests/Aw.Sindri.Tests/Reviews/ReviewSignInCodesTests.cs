using Aw.Connectors.Core;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>Which connector codes make the Reviews list ask to sign in again (#5068): a token GitHub refused, not an answer Sindri can't read.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewSignInCodesTests
{
    private static readonly DateTimeOffset _day = new(2026, 11, 11, 7, 59, 0, TimeSpan.Zero);

    [Fact]
    public void A_rejected_token_reads_needs_sign_in_and_says_to_reconnect()
    {
        var source = new ProjectSourceFreshness("github", Usable: true, _day, ConnectorsErrors.Unauthorized.Code);

        var row = ReviewFreshness.Row(source, _day);
        var stale = ReviewFreshness.Stale(source);

        Assert.Equal("needs sign-in", row.Text);
        Assert.EndsWith("GitHub didn't accept the sign-in. Reconnect GitHub.", stale?.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_github_answer_sindri_cannot_read_reads_not_answering_and_says_github_didnt_answer()
    {
        var source = new ProjectSourceFreshness("github", Usable: true, _day, ConnectorsErrors.BadReply.Code);

        var row = ReviewFreshness.Row(source, _day);
        var stale = ReviewFreshness.Stale(source);

        Assert.Equal("not answering", row.Text);
        Assert.EndsWith("GitHub didn't answer.", stale?.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_token_refused_connector_codes_are_sign_in_codes()
    {
        string[] refused = [ConnectorsErrors.Unauthorized.Code, ConnectorsErrors.AccessDenied.Code];

        var wrong = ConnectorsErrors.All
            .Where(d => ReviewConnectRules.IsSignInCode(d.Code) != refused.Contains(d.Code, StringComparer.Ordinal))
            .Select(d => $"{d.Code} ({d.Title}): sign-in code is {ReviewConnectRules.IsSignInCode(d.Code)}, expected {refused.Contains(d.Code, StringComparer.Ordinal)}")
            .ToList();

        Assert.Empty(wrong);
    }
}
