using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Tests.Skills;

[Lane(TestLane.Unit)]
public sealed class PrFetchDiagnosticsTests
{
    [Theory]
    [InlineData("fatal: couldn't find remote ref refs/pull/7/head", "check that the PR exists")]
    [InlineData("error: remote ref does not exist", "check that the PR exists")]
    [InlineData("git@github.com: Permission denied (publickey).", "check credentials")]
    [InlineData("fatal: The requested URL returned error: 403", "check credentials")]
    [InlineData("fatal: unable to access origin: Connection timed out", "whether origin is reachable")]
    [InlineData("remote: Repository not found.", "check the repository path, credentials and read permission")]
    public void A_fetch_failure_distinguishes_missing_refs_from_access_errors_and_uncertain_causes(string error, string advice)
    {
        var message = PrHeadFetch.FetchFailure(7, new GitRun(128, string.Empty, error));

        Assert.Contains(advice, message, StringComparison.Ordinal);
    }

    [Fact]
    public void Authentication_errors_keep_the_advice_but_redact_the_token()
    {
        var token = "ghp_" + new string('a', 36);
        var error = $"fatal: Authentication failed for '{token}'";

        var message = PrHeadFetch.FetchFailure(7, new GitRun(128, string.Empty, error));

        Assert.Contains("check credentials", message, StringComparison.Ordinal);
        Assert.DoesNotContain(token, message, StringComparison.Ordinal);
    }
}
