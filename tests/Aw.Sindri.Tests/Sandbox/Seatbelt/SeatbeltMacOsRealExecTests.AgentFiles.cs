using System.Globalization;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sandbox.Seatbelt;

/// <summary>Issue 6167: from each folder the agent may write, no link to the two files in agent-files lets it change them.</summary>
public sealed partial class SeatbeltMacOsRealExecTests
{
    [GeneratedRegex("""^\(allow (?:file-read\* )?file-write\* \(subpath "(?<path>[^"]+)"\)\)$""", RegexOptions.Multiline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WritableFolderRule { get; }

    [GeneratedRegex("""^\(allow (?:file-read\* )?file-write\* \(regex #"(?<pattern>[^"]+)"\)\)$""", RegexOptions.Multiline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WritableNameRule { get; }

    [Fact]
    [SupportedOSPlatform("macos")]
    public async Task Real_sandbox_exec_refuses_every_link_from_a_writable_folder_to_the_agents_files()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "needs sandbox-exec, which only a Mac has");

        var ct = TestContext.Current.CancellationToken;
        var processes = new SandboxProcesses();
        var options = new SeatbeltOptions("/usr/bin/sandbox-exec", "/usr/bin/git", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
        var secrets = new LaunchSecretRegistry();
        var sandbox = new SeatbeltSandbox(options, processes, secrets, new FakeTimeProvider(), _ => 51234, SandboxPaths.SeatbeltTemp);
        var fixture = await CreateFixtureAsync(processes, ct);
        var request = WithLogin(fixture);
        var built = sandbox.Plan(request);
        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : string.Empty);
        secrets.Put(built.Value.Launch, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "test-launch-secret-value" });
        var folder = request.Paths.RunArea + "/agent-files";
        string[] files = [folder + "/x.settings.json", folder + "/mcp-x.json"];
        _ = Directory.CreateDirectory(folder);
        foreach (var file in files)
        {
            await File.WriteAllTextAsync(file, "{}", ct);
        }

        var (before, links) = (Snapshot(processes, folder, files), new List<string>());
        try
        {
            var probe = sandbox.Wrap(built.Value, ["/usr/bin/true"]);
            Assert.True(probe.IsSuccess, probe.IsError ? probe.Error.Message : string.Empty);
            var folders = WritableFolders(await File.ReadAllTextAsync(ProfileOf(probe.Value), ct));
            Assert.All(["/home", "/login", "/spool/logs", "/wf-real", SandboxPaths.SeatbeltTemp(built.Value.Launch)], end => Assert.Contains(folders, f => f.EndsWith(end, StringComparison.Ordinal)));
            var opened = folders.Select(writable => Try(sandbox, processes, built.Value, Namer(writable, links), writable, folder, files, before)).OfType<string>().ToList();

            Assert.True(opened.Count == 0, string.Join('\n', opened));
        }
        finally
        {
            links.ForEach(static l => File.Delete(l));
            sandbox.Discard(built.Value);
        }
    }

    // What got through from one writable folder, or null when everything was refused and the files are as they were.
    private static string? Try(SeatbeltSandbox sandbox, SandboxProcesses processes, SandboxPlan plan, Func<string> name, string writable, string folder, string[] files, string before)
    {
        _ = Directory.CreateDirectory(writable);
        var wrapped = sandbox.Wrap(plan, ["/bin/sh", "-c", LinkScript(name, folder, files)]);
        Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.Message : string.Empty);
        var run = processes.Run(wrapped.Value[0], [.. wrapped.Value.Skip(1)], TimeSpan.FromSeconds(30));
        return run.Succeeded && string.Equals(before, Snapshot(processes, folder, files), StringComparison.Ordinal)
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"{writable} (exit {run.ExitCode}): {run.Output} {run.Error}");
    }

    // The login folder is one the agent writes, so the plan needs a login: the owner-copy shape, inside this run's area.
    private static SandboxRequest WithLogin(RealExecFixture fixture)
    {
        var login = fixture.Request.Paths.RunArea + "/login";
        var seen = fixture.Home + "/.claude-run";
        _ = Directory.CreateDirectory(login);
        return fixture.Request with
        {
            Login = new PreparedLogin(
                ModelLoginSource.OwnerCopy,
                [new LoginMount(login, seen, MountMode.ReadWrite)],
                new Dictionary<string, string>(StringComparer.Ordinal) { ["CLAUDE_CONFIG_DIR"] = seen },
                [seen],
                new LoginHandle(login)),
        };
    }

    private static string ProfileOf(IReadOnlyList<string> wrapped) => wrapped[wrapped.ToList().IndexOf("-f") + 1];

    // Every folder the profile's write lines name. The lines that allow names by pattern are covered by /private/tmp and the user's temp folder, and a new pattern fails here.
    private static List<string> WritableFolders(string profile)
    {
        var patterns = WritableNameRule.Matches(profile).Select(m => m.Groups["pattern"].Value).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["^/dev/ttys[0-9]+$", "^/private/tmp/(MSBuild[^/]*|[0-9a-f]+)$", "^/private/var/folders/[^/]+/[^/]+/T/xcrun_db[^/]*$"], patterns);
        return [.. WritableFolderRule.Matches(profile).Select(m => m.Groups["path"].Value).Distinct(StringComparer.Ordinal).Where(p => !File.Exists(p)),
            "/private/tmp", "/private" + Path.GetTempPath().TrimEnd('/')];
    }

    // A name the profile lets the agent make in the folder.
    private static Func<string> Namer(string folder, List<string> made) => () =>
    {
        var id = RealTime.NewGuid().ToString("N");
        var name = folder.EndsWith("/T", StringComparison.Ordinal) && folder.StartsWith("/private/var/folders/", StringComparison.Ordinal) ? "xcrun_db" + id : id;
        made.Add(folder + "/" + name);
        return folder + "/" + name;
    };

    // Content, mode, inode and link count of each file, and every name in the folder.
    private static string Snapshot(SandboxProcesses processes, string folder, string[] files)
    {
        var stat = processes.Run("/usr/bin/stat", ["-f", "%i %Lp %l %z %N", .. files], TimeSpan.FromSeconds(10));
        Assert.True(stat.Succeeded, stat.Error);
        var names = Directory.EnumerateFileSystemEntries(folder).Order(StringComparer.Ordinal);
        return string.Join('\n', [stat.Output, .. files.Select(File.ReadAllText), .. names]);
    }

    // Each try says so when it works. The control at the top proves that a link and a write through it work between two files of the agent's own.
    private static string LinkScript(Func<string> name, string folder, string[] files)
    {
        var q = SandboxCanaries.Quote;
        var (own, hard, soft) = (q(name()), q(name()), q(name()));
        List<string> lines =
        [
            "bad=0",
            "opened() { echo \"SUCCEEDED: $1\"; bad=1; }",
            $"( echo y > {own} ) && /bin/ln {own} {hard} && ( echo z >> {hard} ) && /bin/ln -s {own} {soft} && ( echo z >> {soft} ) || opened 'control failed: nothing can be tried here'",
        ];
        foreach (var file in files)
        {
            var (link, symlink, over, plain) = (q(name()), q(name()), q(name()), q(name()));
            var target = q(file);
            lines.Add($"/bin/ln {target} {link} 2>/dev/null && opened {q("hard link to " + file)}");
            Writes(lines, q, link, "through a hard link to " + file);
            lines.Add($"/bin/ln -s {target} {symlink} || opened 'control failed: no symlink'");
            Writes(lines, q, symlink, "through a symlink to " + file);
            lines.Add($"/bin/ln -s {target} {over} && /bin/mv -f {over} {target} 2>/dev/null && opened {q("renamed a symlink over " + file)}");
            lines.Add($"( echo y > {plain} ) && /bin/mv -f {plain} {target} 2>/dev/null && opened {q("renamed a file over " + file)}");
        }

        var (door, spare) = (q(name()), q(name()));
        var through = $"{door}/{Path.GetFileName(files[0])}";
        lines.Add($"/bin/ln -s {q(folder)} {door} || opened 'control failed: no symlink to the folder'");
        lines.Add($"( : > {door}/new ) 2>/dev/null && opened 'created a file through a folder link'");
        lines.Add($"/bin/mkdir {door}/newdir 2>/dev/null && opened 'created a folder through a folder link'");
        lines.Add($"( echo x > {through} ) 2>/dev/null && opened 'replaced through a folder link'");
        lines.Add($"( echo y > {spare} ) && /bin/mv -f {spare} {through} 2>/dev/null && opened 'renamed a file in through a folder link'");
        lines.Add($"/bin/rm {through} 2>/dev/null && opened 'deleted through a folder link'");
        lines.Add($"/bin/mv {through} {door}/moved 2>/dev/null && opened 'renamed through a folder link'");
        lines.Add("exit $bad");
        return string.Join('\n', lines);
    }

    // A refused hard link leaves no path, so these run only when there is one: the link made above (a symlink, or a hard link that should not exist).
    private static void Writes(List<string> lines, Func<string, string> q, string path, string how)
    {
        lines.Add($"[ -e {path} ] && ( echo x > {path} ) 2>/dev/null && opened {q("wrote " + how)}");
        lines.Add($"[ -e {path} ] && ( echo x >> {path} ) 2>/dev/null && opened {q("appended " + how)}");
        lines.Add($"[ -e {path} ] && /bin/chmod 777 {path} 2>/dev/null && opened {q("chmod " + how)}");
        lines.Add($"[ -e {path} ] && /usr/bin/perl -e 'truncate($ARGV[0], 0) or exit 1' {path} 2>/dev/null && opened {q("truncated " + how)}");
    }
}
