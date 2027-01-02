using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Skills;

[Lane(TestLane.Integration)]
public sealed class PrFetchDiagnosticsTests
{
    [Theory]
    [InlineData(false, "refs/pull/7/head", "check that the PR exists on origin")]
    [InlineData(true, "Permission denied", "check credentials and read permission for origin")]
    public async Task Git_fetch_reports_different_remedies_for_missing_refs_and_denied_access(bool denied, string diagnostic, string advice)
    {
        using var work = await TempGitRepo.Create();
        using var origin = await TempGitRepo.Create();
        // Git runs a local process in place of SSH. Disable other transports except the local fixture.
        _ = await work.Git("config", "protocol.allow", "never");
        _ = await work.Git("config", "protocol.file.allow", "always");
        _ = await work.Git("config", "protocol.ssh.allow", "always");
        _ = await work.Git("config", "ssh.variant", "ssh");
        _ = await work.Git("config", "core.sshCommand", "sh -c 'echo Permission denied >&2; exit 255'");
        _ = await work.Git("remote", "add", "origin", denied ? "ssh://git@denied.invalid/acme/api.git" : origin.Path);
        var instance = InstanceAddress.From("ITM-00000000000000000000000000000001/review/1");
        var request = A.LaunchRequest().Unattended(new StepArgs(Model: null, Policy: null, new StepRef("review", "agent"))).OnInstance(instance, RunToken.For(1, 1)).Build() with
        {
            RepoPath = work.Path,
            Skill = new SkillLaunch("review", SkillTarget.ClaudeCode, SkillFixtures.Review, new Dictionary<string, string>(StringComparer.Ordinal) { ["pr"] = "7" }),
        };

        var result = await PrHeadFetch.For(request, TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.SkillPrFetchFailed.Code, result.Error.Code);
        Assert.Contains(diagnostic, result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(advice, result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(await work.Git("for-each-ref", "refs/heads/sindri"));
    }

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
