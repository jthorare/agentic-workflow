using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Features.RunDoctor;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Setup;

/// <summary>Doctor's per-repo 'pre-commit:&lt;repo&gt;' line (cutover spec §6.2 item 2): it replaces the single 'setup:repo-hook' warning once the hook reader is registered.</summary>
public sealed class SetupDoctorRepoHookTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<IReadOnlyList<DoctorCheck>> All(params RepoHookState[] states) =>
        await new SetupDoctor(InMemorySetupFacts.AllDone(), new FixedHooks(states)).Run(Token);

    [Fact, Trait("Lane", "unit")]
    public async Task A_repo_with_the_v3_hook_is_ok()
    {
        var checks = await All(new RepoHookState("demo", "/work/demo", HookKind.V3));

        var check = Assert.Single(checks, static c => c.Name == "pre-commit:demo");
        Assert.Equal((CheckState.Ok, null), (check.State, check.Fix));
        Assert.DoesNotContain(checks, static c => c.Name == "setup:repo-hook");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HookKind.None)]
    [InlineData(HookKind.V2)]
    [InlineData(HookKind.V1)]
    public async Task A_repo_with_no_hook_or_a_ts_hook_warns_with_the_install_command(HookKind kind)
    {
        var check = Assert.Single(await All(new RepoHookState("demo", "/work/demo", kind)), static c => c.Name == "pre-commit:demo");

        Assert.Equal(CheckState.Warn, check.State);
        Assert.Equal("sindri scrub --install-pre-commit --repo /work/demo", check.Fix);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_repo_with_a_foreign_hook_warns_and_says_to_add_the_scan_by_hand()
    {
        var check = Assert.Single(await All(new RepoHookState("demo", "/work/demo", HookKind.Foreign)), static c => c.Name == "pre-commit:demo");

        Assert.Equal(CheckState.Warn, check.State);
        Assert.Contains("scrub --staged", check.Fix, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Each_repo_gets_its_own_line()
    {
        var checks = await All(new RepoHookState("a", "/work/a", HookKind.V3), new RepoHookState("b", "/work/b", HookKind.None));

        Assert.Equal(["pre-commit:a", "pre-commit:b"], checks.Where(static c => c.Name.StartsWith("pre-commit:", StringComparison.Ordinal)).Select(static c => c.Name), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_repo_with_its_own_pre_push_hook_warns_that_the_push_check_is_not_installed()
    {
        var checks = await All(new RepoHookState("demo", "/work/demo", HookKind.V3) { OwnPrePush = true }, new RepoHookState("other", "/work/other", HookKind.V3));

        var check = Assert.Single(checks, static c => c.Name.StartsWith("pre-push:", StringComparison.Ordinal));
        Assert.Equal(("pre-push:demo", CheckState.Warn), (check.Name, check.State));
        Assert.Equal("the repo has its own pre-push hook, so Sindri's push check is not installed", check.Detail);
        Assert.Equal("make the pre-push hook in /work/demo refuse a push to main, and run 'sindri scrub --pushed <local sha>:<remote sha> || exit 1' for each pushed ref that is not a delete", check.Fix);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_own_pre_push_hook_that_names_the_secret_scan_is_ok_and_says_what_is_not_checked()
    {
        var checks = await All(new RepoHookState("demo", "/work/demo", HookKind.V3) { OwnPrePush = true, OwnPrePushScans = true });

        var check = Assert.Single(checks, static c => c.Name == "pre-push:demo");
        Assert.Equal((CheckState.Ok, null), (check.State, check.Fix));
        Assert.Equal("the repo's own pre-push hook names the secret scan; Sindri can't check that it refuses a push to main", check.Detail);
    }

    private sealed class FixedHooks(RepoHookState[] states) : IRepoHookStates
    {
        public ValueTask<IReadOnlyList<RepoHookState>> Read(CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<RepoHookState>>(states);
    }
}
