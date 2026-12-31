using System.Runtime.Versioning;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sandbox.Seatbelt;

/// <summary>A launch with an unusual place for Sindri's home doesn't start.</summary>
public sealed partial class SeatbeltMacOsRealExecTests
{
    [Theory]
    [InlineData("first", false)]
    [InlineData("first", true)]
    [InlineData("second", false)]
    [InlineData("second", true)]
    [InlineData("third", false)]
    [InlineData("third", true)]
    [InlineData("fourth", false)]
    [InlineData("fourth", true)]
    [SupportedOSPlatform("macos")]
    public async Task Real_sandbox_exec_never_starts_a_launch_with_an_unusual_place(string place, bool readOnly)
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "needs sandbox-exec, which only a Mac has");

        var ct = TestContext.Current.CancellationToken;
        var processes = new SandboxProcesses();
        var options = new SeatbeltOptions("/usr/bin/sandbox-exec", "/usr/bin/git", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
        var secrets = new LaunchSecretRegistry();
        var sandbox = new SeatbeltSandbox(options, processes, secrets, new FakeTimeProvider(), _ => 51234, SandboxPaths.SeatbeltTemp);
        var id = RealTime.NewGuid().ToString("N")[..12];
        var root = string.Equals(place, "second", StringComparison.Ordinal) ? "/private/tmp/" + id : _root + "/place-" + id;
        try
        {
            var fixture = await CreateFixtureUnderAsync(root, _root + "/repo-" + id, processes, ct);
            var request = Placed(fixture, place, readOnly, "/private/tmp/" + id);

            var planned = sandbox.Plan(request);
            var started = planned.IsSuccess && await StartsAsync(sandbox, secrets, planned.Value, request.Host.SindriHome, ct);

            Assert.False(started, "the launch started");
        }
        finally
        {
            foreach (var made in new[] { root, "/private/tmp/" + id }.Where(Directory.Exists))
            {
                Directory.Delete(made, recursive: true);
            }
        }
    }

    private static SandboxRequest Placed(RealExecFixture fixture, string place, bool readOnly, string target)
    {
        var request = readOnly ? fixture.Request with { Policy = new StepPolicy([], StepPermissionMode.ReadOnly, WritablePath: null) } : fixture.Request;
        if (string.Equals(place, "second", StringComparison.Ordinal))
        {
            return request;
        }

        if (string.Equals(place, "fourth", StringComparison.Ordinal))
        {
            var door = fixture.Home + "/door";   // the same folders, reached through a link
            _ = Directory.CreateDirectory(target);
            _ = Directory.CreateSymbolicLink(door, target);
            return At(request, door + "/state", door + "/state/sindri-app");
        }

        var state = string.Equals(place, "third", StringComparison.Ordinal) ? fixture.Worktree + "/state" : request.Host.StateDir;
        var sindriHome = state + (string.Equals(place, "third", StringComparison.Ordinal) ? "/sindri-app" : "/logs/sindri-app");
        return At(request, state, sindriHome);
    }

    private static SandboxRequest At(SandboxRequest request, string state, string sindriHome)
    {
        var paths = request.Paths with { RunArea = sindriHome + "/workflow/areas/run-1", RunDirectory = sindriHome + "/workflow/runs/x/s/1" };
        _ = Directory.CreateDirectory(paths.RunArea);
        _ = Directory.CreateDirectory(paths.RunDirectory);
        return request with { Host = request.Host with { StateDir = state, SindriHome = sindriHome }, Paths = paths };
    }

    private static async Task<bool> StartsAsync(SeatbeltSandbox sandbox, LaunchSecretRegistry secrets, SandboxPlan plan, string sindriHome, CancellationToken ct)
    {
        secrets.Put(plan.Launch, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "test-launch-secret-value" });
        _ = Directory.CreateDirectory(SessionHomePaths.For(sindriHome, plan.Launch));
        try
        {
            return (await sandbox.SelfCheck(plan, ct)).IsSuccess;
        }
        finally
        {
            sandbox.Discard(plan);
        }
    }
}
