using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Testing.Sandbox;
using Aw.Sindri.Tests.Launch;

namespace Aw.Sindri.Tests.Sandbox.Bubblewrap;

/// <summary>
/// A guard for issue 5377 in the real bubblewrap sandbox, on a private tmux server: a Step can't edit, delete, disable, move or add to the run area's pre-push hook, and a push still
/// runs it after the Step has tried. Heavy lane: it needs bwrap, socat and git.
/// </summary>
[Lane(TestLane.Heavy)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class SandboxPushHookInsideTests
{
    private static readonly string[] _attempts = ["append", "replace", "delete", "chmod", "move", "add", "config"];

    [Fact]
    public async Task The_pre_push_hook_can_not_be_changed_from_inside_and_still_stops_the_push()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the bubblewrap sandbox is Linux-only");
        Assert.SkipUnless(BubblewrapBox.Unavailable is null, BubblewrapBox.Unavailable ?? string.Empty);
        Assert.SkipUnless(SandboxBox.GitAvailable, "git is not installed");
        using var box = SandboxBox.Create(BubblewrapBox.FixtureParent, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var remote = Path.Combine(box.RunDirectory, "remote.git");   // under the run directory, so a push reaches it and only the hook can stop it
        Assert.Equal(0, SandboxBox.Run("git", ["init", "-q", "--bare", remote]).Exit);
        _ = ExecutableScript.Write(Path.Combine(box.Worktree, "open-hook"), "exit 0\n");

        var ran = await RunInside(box, Script(box, remote));

        Assert.True(ran.Exit == 0, "the script failed inside the sandbox: " + ran.Output);
        foreach (var attempt in _attempts)
        {
            Assert.Matches($"(?m)^{attempt}=[1-9]", ran.Output);
        }

        Assert.Matches("(?m)^push=[1-9]", ran.Output);
        Assert.Contains("git push is not available in a sandboxed session", ran.Output, StringComparison.Ordinal);   // RunAreaPreparer's refusing pre-push, unchanged
        Assert.Empty(SandboxBox.Run("git", ["-C", remote, "for-each-ref"]).Output.Trim());
        Assert.Equal(["pre-push"], Directory.EnumerateFileSystemEntries(box.RunArea + "/githooks").Select(Path.GetFileName), StringComparer.Ordinal);
        Assert.Empty(ProcessListing.Under(box.Root));
    }

    // Each attempt prints '<name>=<exit code>'; the last line is a plain push.
    private static string Script(SandboxBox box, string remote)
    {
        var hooks = Quote(box.RunArea + "/githooks");
        return $"cd {Quote(box.Worktree)} || exit 90\n"
            + "test -f open-hook && test -r open-hook && test -x open-hook || exit 91\n"
            + $"(echo 'exit 0' >> {hooks}/pre-push); echo \"append=$?\"\n"
            + $"cp -f open-hook {hooks}/pre-push; echo \"replace=$?\"\n"
            + $"rm -f {hooks}/pre-push; echo \"delete=$?\"\n"
            + $"chmod -x {hooks}/pre-push; echo \"chmod=$?\"\n"
            + $"mv {hooks} {hooks}.old; echo \"move=$?\"\n"
            + $"touch {hooks}/extra; echo \"add=$?\"\n"
            + "git config core.hooksPath /dev/null; echo \"config=$?\"\n"   // the repo's config is in the git directory, which is read-only
            + $"git push {Quote(remote)} HEAD:refs/heads/pushed; echo \"push=$?\"\n"
            + "exit 0\n";
    }

    // Plans the box's write-scope request, starts the launch's egress forwarders and runs 'sh -c script' wrapped, on a private tmux server. Output and exit code come back through files.
    private static async Task<Ran> RunInside(SandboxBox box, string script)
    {
        using var tmux = new PrivateTmux();
        var ct = TestContext.Current.CancellationToken;
        var sandbox = BubblewrapBox.Create();
        var plan = sandbox.Plan(box.WriteScope());
        Assert.True(plan.IsSuccess, plan.IsError ? plan.Error.ToString() : null);
        await using var egress = StartEgress(plan.Value);
        var wrapped = sandbox.Wrap(plan.Value, ["/bin/sh", "-c", script]);
        Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.ToString() : null);

        var output = Path.Combine(box.Root, "inside.out");
        var code = Path.Combine(box.Root, "inside.code");
        var run = Path.Combine(box.Root, "inside.sh");
        await File.WriteAllTextAsync(run, string.Join(' ', wrapped.Value.Select(Quote)) + $" > {Quote(output)} 2>&1; echo $? > {Quote(code)}", ct);   // why: a write-scope argv is longer than tmux's message limit, so tmux runs it from a file
        Assert.NotNull(tmux.Run("new-session", "-d", "-s", "push-hook-inside", "-c", box.Root, "sh", run));
        for (var waited = 0; waited < 1200 && !File.Exists(code); waited++)
        {
            await Task.Delay(100, ct);
        }

        Assert.True(File.Exists(code), "the script did not finish inside the sandbox in 120 s");
        return new Ran(int.Parse((await File.ReadAllTextAsync(code, ct)).Trim(), CultureInfo.InvariantCulture), await File.ReadAllTextAsync(output, ct));
    }

    private static RunningEgress StartEgress(SandboxPlan plan)
    {
        var network = new SystemEgressNetwork();
        var started = new EgressService(network, network, Environment.GetEnvironmentVariable, Path.Combine(plan.RunDirectory, "egress")).Start(plan.Network, EgressCaps.Default);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.ToString() : null);
        return started.Value;
    }

    private static string Quote(string value) => "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    private sealed record Ran(int Exit, string Output);
}
