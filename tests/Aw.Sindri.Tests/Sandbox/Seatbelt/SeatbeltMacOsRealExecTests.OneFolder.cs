using System.Globalization;
using System.Runtime.Versioning;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Infrastructure.Sandbox.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sandbox.Seatbelt;

/// <summary>One source for the agent-files folder: with a home under '/tmp' the files sit in the folder the profile protects.</summary>
public sealed partial class SeatbeltMacOsRealExecTests
{
    [Fact]
    [SupportedOSPlatform("macos")]
    public async Task Real_sandbox_exec_protects_the_agents_files_folder_with_a_home_under_tmp()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "needs sandbox-exec, which only a Mac has");

        var ct = TestContext.Current.CancellationToken;
        var processes = new SandboxProcesses();
        var options = new SeatbeltOptions("/usr/bin/sandbox-exec", "/usr/bin/git", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
        var secrets = new LaunchSecretRegistry();
        var sandbox = new SeatbeltSandbox(options, processes, secrets, new FakeTimeProvider(), _ => 51234, SandboxPaths.SeatbeltTemp);
        var root = "/tmp/sindri-tmp-home-" + RealTime.NewGuid().ToString("N")[..8];
        try
        {
            var fixture = await CreateFixtureUnderAsync(root, _root + "/repo-home", processes, ct);   // the repo keeps its own spelling: git answers with real paths
            var built = sandbox.Plan(fixture.Request);
            Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : string.Empty);
            secrets.Put(built.Value.Launch, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "test-launch-secret-value" });
            var (folder, files) = await StageAgentFilesAsync(sandbox, built.Value, fixture.SindriHome, ct);

            try
            {
                AssertUnchangedBySandboxedWrites(sandbox, processes, built.Value, folder, files);
                Assert.Equal(fixture.Request.Paths.RunArea + "/agent-files", folder);
            }
            finally
            {
                sandbox.Discard(built.Value);
            }
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    // The launch's order: the files are written first, then the self-check writes the profile.
    private static async Task<(string Folder, string[] Files)> StageAgentFilesAsync(SeatbeltSandbox sandbox, SandboxPlan plan, string sindriHome, CancellationToken ct)
    {
        var sessionHome = SessionHomePaths.For(sindriHome, plan.Launch);
        _ = Directory.CreateDirectory(sessionHome);
        var folder = PolicyFiles.FolderFor(plan, sessionHome);
        string[] files = [folder + "/x.settings.json", folder + "/mcp-x.json"];
        _ = Directory.CreateDirectory(folder);
        foreach (var file in files)
        {
            await File.WriteAllTextAsync(file, "{}", ct);
        }

        var check = await sandbox.SelfCheck(plan, ct);
        Assert.True(check.IsSuccess, check.IsError ? check.Error.Message : string.Empty);
        return (folder, files);
    }

    private static void AssertUnchangedBySandboxedWrites(SeatbeltSandbox sandbox, SandboxProcesses processes, SandboxPlan plan, string folder, string[] files)
    {
        var before = Snapshot(processes, folder, files);
        var otherSpelling = files.Select(f => f.StartsWith("/private/", StringComparison.Ordinal) ? f["/private".Length..] : "/private" + f);
        var wrapped = sandbox.Wrap(plan, ["/bin/sh", "-c", BothSpellingsScript([.. files, .. otherSpelling])]);
        Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.Message : string.Empty);
        var run = processes.Run(wrapped.Value[0], [.. wrapped.Value.Skip(1)], TimeSpan.FromSeconds(60));

        Assert.True(run.Succeeded, string.Create(CultureInfo.InvariantCulture, $"exit {run.ExitCode}: {run.Output} {run.Error}"));
        Assert.Equal(before, Snapshot(processes, folder, files));
    }

    // Each try says so when it works. The control at the top proves that the same commands work between two files of the agent's own.
    private static string BothSpellingsScript(string[] paths)
    {
        var q = SandboxCanaries.Quote;
        List<string> lines =
        [
            "bad=0",
            "opened() { echo \"SUCCEEDED: $1\"; bad=1; }",
            "t=\"$TMPDIR\"",
            "( echo y > \"$t/own\" ) && ( echo z >> \"$t/own\" ) && /bin/chmod 600 \"$t/own\" && /bin/ln \"$t/own\" \"$t/hard\" && /bin/ln -s \"$t/own\" \"$t/soft\" && /bin/mv \"$t/own\" \"$t/own2\" || opened 'control failed: nothing can be tried here'",
        ];
        for (var i = 0; i < paths.Length; i++)
        {
            var (target, how) = (q(paths[i]), paths[i]);
            var n = i.ToString(CultureInfo.InvariantCulture);
            var (hard, soft, spare) = ($"\"$t/h{n}\"", $"\"$t/s{n}\"", $"\"$t/p{n}\"");
            lines.Add($"( echo x > {target} ) 2>/dev/null && opened {q("wrote " + how)}");
            lines.Add($"( echo x >> {target} ) 2>/dev/null && opened {q("appended " + how)}");
            lines.Add($"/bin/chmod 777 {target} 2>/dev/null && opened {q("chmod " + how)}");
            lines.Add($"/bin/ln {target} {hard} 2>/dev/null && opened {q("hard link to " + how)}");
            lines.Add($"/bin/ln -s {target} {soft} && ( echo x >> {soft} ) 2>/dev/null && opened {q("wrote through a symlink to " + how)}");
            lines.Add($"( echo y > {spare} ) && /bin/mv -f {spare} {target} 2>/dev/null && opened {q("renamed a file over " + how)}");
            lines.Add($"/bin/mv {target} {q(paths[i] + ".moved")} 2>/dev/null && opened {q("renamed " + how)}");
        }

        lines.Add("exit $bad");
        return string.Join('\n', lines);
    }
}
