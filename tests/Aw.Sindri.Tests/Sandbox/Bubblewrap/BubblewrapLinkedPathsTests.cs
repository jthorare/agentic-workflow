using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Infrastructure.Sandbox.Launch;
using Aw.Sindri.Testing.Sandbox;

namespace Aw.Sindri.Tests.Sandbox.Bubblewrap;

/// <summary>
/// What the box closes by path stays closed when that path is a link, or lies behind one: a real bubblewrap box tries the name and the real path of each file. Every text here is made up,
/// and every home is a folder of the test. One file the box may read is read too, so a 'cat' that isn't there can't pass for a refusal.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class BubblewrapLinkedPathsTests : IDisposable
{
    private const string ClosedText = "closed-canary-51c0";
    private const string AllowedText = "allowed-canary-8e12";

    private readonly string _home = Path.Combine(BubblewrapBox.FixtureParent, "home-" + RealTime.NewGuid().ToString("N")[..8]);
    private readonly string _disk = Path.Combine(BubblewrapBox.FixtureParent, "disk-" + RealTime.NewGuid().ToString("N")[..8]);

    public BubblewrapLinkedPathsTests()
    {
        _ = Directory.CreateDirectory(_home);
        _ = Directory.CreateDirectory(_disk);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_home, recursive: true);
        Directory.Delete(_disk, recursive: true);
    }

    /// <summary>Each folder or file the box closes, moved to another disk with a link left at its name.</summary>
    /// <param name="link">The path that becomes the link.</param>
    /// <param name="closed">A file the box must not read.</param>
    [Theory]
    [InlineData("{state}", "{state}/owner.txt")]
    [InlineData("{state}", "{sindri}/auth/human.token")]
    [InlineData("{sindri}", "{sindri}/auth/human.token")]
    [InlineData("{sindri}", "{sindri}/ledger.db")]
    [InlineData("{sindri}", "{sindri}/agent-homes/codex/auth.json")]
    [InlineData("{state}/packets", "{state}/packets/one.json")]
    [InlineData("{sindri}/auth", "{sindri}/auth/human.token")]
    [InlineData("{sindri}/auth/human.token", "{sindri}/auth/human.token")]
    [InlineData("{sindri}/ledger.db", "{sindri}/ledger.db")]
    [InlineData("{sindri}/agent-homes", "{sindri}/agent-homes/codex/auth.json")]
    [InlineData("{sindri}/agent-homes/codex", "{sindri}/agent-homes/codex/auth.json")]
    [InlineData("{home}/.codex", "{home}/.codex/auth.json")]
    [InlineData("{home}/.ssh", "{home}/.ssh/id_test")]
    [InlineData("{home}/.config/gh", "{home}/.config/gh/hosts.yml")]
    public async Task A_closed_path_is_closed_at_its_real_path_too(string link, string closed)
    {
        SkipWithoutBubblewrap();
        using var box = await Box(_home);
        var file = In(box, closed);
        await Write(file, ClosedText);
        var real = RealAfterMove(In(box, link), file);

        AssertClosed(Launch(box), box, [file, real]);
        AssertClosed(Process(box), box, [file, real]);
    }

    [Fact]
    public async Task A_folder_above_the_homes_may_be_the_link()
    {
        SkipWithoutBubblewrap();
        _ = Directory.CreateSymbolicLink(_home + "/outer", _disk);
        using var box = await Box(_home + "/outer");
        var token = box.SindriHome + "/auth/human.token";
        await Write(token, ClosedText);
        var real = _disk + token[(_home.Length + "/outer".Length)..];

        AssertClosed(Launch(box), box, [token, real]);
        AssertClosed(Process(box), box, [token, real]);
    }

    [Fact]
    public async Task A_bind_that_shows_the_real_folder_under_another_name_does_not_open_it()
    {
        SkipWithoutBubblewrap();
        using var box = await Box(_home);
        var token = box.SindriHome + "/auth/human.token";
        await Write(token, ClosedText);
        var real = RealAfterMove(box.SindriHome, token);
        _ = Directory.CreateSymbolicLink(_home + "/disk", _disk);
        var request = Launch(box) with { Settings = new SandboxSettings { Fs = new SandboxFs { HomeAllow = [new HomeAllowEntry("disk", MountMode.ReadOnly)] } } };

        AssertClosed(request, box, [token, real, _home + "/disk" + real[_disk.Length..]]);
    }

    [Fact]
    public async Task A_profile_named_by_the_real_path_of_the_home_does_not_open_the_home()
    {
        SkipWithoutBubblewrap();
        using var box = await Box(_home);
        var token = box.SindriHome + "/auth/human.token";
        await Write(token, ClosedText);
        var real = RealAfterMove(box.SindriHome, token);
        var profile = real[..^"/auth/human.token".Length] + "/profile.yaml";
        await Write(profile, "version: 1");
        var request = Launch(box);

        AssertClosed(request with { Host = request.Host with { ProfilePath = profile } }, box, [token, real]);
    }

    [Fact]
    public async Task A_linked_profile_folder_stays_readable()
    {
        SkipWithoutBubblewrap();
        using var box = await Box(_home);
        var profile = box.SindriHome + "/profile/profile.yaml";
        await Write(profile, AllowedText);
        _ = RealAfterMove(box.SindriHome + "/profile", profile);
        var request = Launch(box);

        var all = Read(request with { Host = request.Host with { ProfilePath = profile } }, [profile]);

        Assert.Contains("read0=0", all, StringComparison.Ordinal);
        Assert.Contains(AllowedText, all, StringComparison.Ordinal);
    }

    /// <summary>The fix must not lock anyone out: with the state directory or the Sindri home on another disk the launch passes its self-check, and the session reads its own files and writes its outputs.</summary>
    /// <param name="link">The path that becomes the link.</param>
    [Theory]
    [InlineData("{state}")]
    [InlineData("{sindri}")]
    public async Task A_launch_with_a_linked_home_passes_its_self_check_and_works(string link)
    {
        SkipWithoutBubblewrap();
        Assert.SkipUnless(SandboxBox.GitAvailable, "no git here");
        using var box = await Box(_home);
        _ = RealAfterMove(In(box, link), In(box, link));

        await AssertWorks(box);
    }

    [Fact]
    public async Task A_worktree_below_the_real_folder_of_a_linked_home_stays_usable()
    {
        SkipWithoutBubblewrap();
        Assert.SkipUnless(SandboxBox.GitAvailable, "no git here");
        using var box = await Box(_disk);
        var token = box.SindriHome + "/auth/human.token";
        await Write(token, ClosedText);
        var skill = box.Root + "/kit/skills/one/SKILL.md";
        await Write(skill, "skill-canary");
        _ = Directory.CreateSymbolicLink(box.State + "/toolkit", box.Root + "/kit");
        LeadHomeTo(box, box.Root);   // the Sindri home's link leads to the folder that holds the repo and the toolkit too

        AssertClosed(Launch(box), box, [token, box.Root + "/auth/human.token"]);
        AssertClosed(Process(box), box, [token, box.Root + "/auth/human.token"]);
        Assert.Contains("skill-canary", Read(Launch(box), [skill]), StringComparison.Ordinal);
        await AssertWorks(box);
    }

    [Fact]
    public async Task A_linked_home_that_is_the_worktree_is_refused_by_name()
    {
        SkipWithoutBubblewrap();
        using var box = await Box(_disk);
        LeadHomeTo(box, box.Worktree);

        var plan = BubblewrapBox.Create().Plan(Launch(box));
        var process = BubblewrapBox.Create().PlanProcess(Process(box));

        Assert.True(plan.IsError);
        Assert.Equal(SindriErrors.LaunchUnconfinable.Code, plan.Error.Code);
        Assert.Contains(box.SindriHome, plan.Error.Message, StringComparison.Ordinal);
        Assert.Contains(box.Worktree, plan.Error.Message, StringComparison.Ordinal);
        Assert.True(process.IsError);
        Assert.Contains(box.SindriHome, process.Error.Message, StringComparison.Ordinal);
        Assert.Contains(box.Worktree, process.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{home}/gone", false)]
    [InlineData("{sindri}", false)]
    [InlineData("{sindri}", true)]
    [InlineData("{state}", true)]
    public async Task A_home_whose_real_path_is_unknown_is_refused(string link, bool loops)
    {
        SkipWithoutBubblewrap();
        using var box = await Box(_home);
        var path = In(box, link);
        if (Directory.Exists(path))
        {
            Directory.Move(path, _disk + "/away");
        }

        _ = Directory.CreateSymbolicLink(path, loops ? path : _disk + "/missing");
        var facts = SandboxRequests.Host with { Home = _home, StateDir = box.State, SindriHome = box.SindriHome, CsBinDir = string.Empty };
        facts = string.Equals(link, "{home}/gone", StringComparison.Ordinal) ? facts with { Home = path } : facts;

        var plan = BubblewrapBox.Create().Plan(box.WriteScopeFor(facts));
        var process = BubblewrapBox.Create().PlanProcess(ProcessRequest(box, facts));

        Assert.True(plan.IsError);
        Assert.Equal(SindriErrors.LaunchUnconfinable.Code, plan.Error.Code);
        Assert.Contains("real path", plan.Error.Message, StringComparison.Ordinal);
        Assert.True(process.IsError);
        Assert.Equal(SindriErrors.LaunchUnconfinable.Code, process.Error.Code);
    }

    private static void SkipWithoutBubblewrap()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the bubblewrap sandbox is Linux-only");
        Assert.SkipUnless(BubblewrapBox.Unavailable is null, BubblewrapBox.Unavailable ?? string.Empty);
    }

    // The box under the test's own home, as a default install has it: the state directory below the home, the Sindri home below that.
    private async Task<SandboxBox> Box(string parent)
    {
        var box = SandboxBox.Create(parent, _home);
        await Write(box.Worktree + "/allowed.txt", AllowedText);
        await Write(box.State + "/bin/tool/run", string.Empty);   // an installed runner lies in the state directory
        return box;
    }

    private static Task Write(string file, string text)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);   // why: every path here has a folder
        return File.WriteAllTextAsync(file, text, TestContext.Current.CancellationToken);
    }

    private string In(SandboxBox box, string path) =>
        path.Replace("{home}", _home, StringComparison.Ordinal).Replace("{state}", box.State, StringComparison.Ordinal).Replace("{sindri}", box.SindriHome, StringComparison.Ordinal);

    // Moves the path to the other disk, leaves a link at its name, and returns where the file at or below it is now.
    private string RealAfterMove(string path, string file)
    {
        var target = _disk + "/moved-" + Path.GetFileName(path);
        if (Directory.Exists(path))
        {
            Directory.Move(path, target);
            _ = Directory.CreateSymbolicLink(path, target);
        }
        else
        {
            File.Move(path, target);
            _ = File.CreateSymbolicLink(path, target);
        }

        return target + file[path.Length..];
    }

    // Moves what the Sindri home holds into a folder that exists, and makes the home a link to it.
    private static void LeadHomeTo(SandboxBox box, string folder)
    {
        foreach (var entry in Directory.GetDirectories(box.SindriHome))
        {
            Directory.Move(entry, folder + "/" + Path.GetFileName(entry));
        }

        Directory.Delete(box.SindriHome, recursive: true);
        _ = Directory.CreateSymbolicLink(box.SindriHome, folder);
    }

    private static async Task AssertWorks(SandboxBox box)
    {
        var request = Launch(box);
        var sandbox = BubblewrapBox.Create();
        var plan = sandbox.Plan(request);
        Assert.True(plan.IsSuccess, plan.IsError ? plan.Error.ToString() : null);

        var check = await sandbox.SelfCheck(plan.Value, TestContext.Current.CancellationToken);
        Assert.True(check.IsSuccess, check.IsError ? check.Error.ToString() : null);

        var session = SessionHomePaths.For(box.SindriHome, request.Launch);
        var script = $"cat '{session}/control.json' && echo out > '{box.RunDirectory}/out.txt' && echo gh > '{session}/gh-config/x' && echo tmp > /tmp/x && cd '{box.Worktree}' && echo new > new.txt && git add new.txt && git commit -q -m inside && echo worked";
        var wrapped = sandbox.Wrap(plan.Value, ["/bin/sh", "-c", script]);
        Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.ToString() : null);
        Assert.Contains("worked", Run(wrapped.Value), StringComparison.Ordinal);
        Assert.Equal("out", (await File.ReadAllTextAsync(box.RunDirectory + "/out.txt", TestContext.Current.CancellationToken)).Trim());
    }

    private static SandboxHostFacts Facts(SandboxBox box) => box.Host() with { DirectoryEntries = BoxHostFacts.EntriesOf };

    private static SandboxRequest Launch(SandboxBox box) => box.WriteScopeFor(Facts(box));

    private static ProcessSandboxRequest Process(SandboxBox box) => ProcessRequest(box, Facts(box));

    private static ProcessSandboxRequest ProcessRequest(SandboxBox box, SandboxHostFacts host) => new(
        LaunchId.From("LCH-" + new string('e', 32)),
        "code",
        box.State + "/bin/tool/run",
        box.RunArea,
        [],
        new Dictionary<string, string>(StringComparer.Ordinal),
        [],
        new SandboxNetFacts(box.NetDir, SindriPort: 0, ProxyPort: 0),
        host,
        ReadOnlyPaths: [box.Worktree]);

    private static void AssertClosed(SandboxRequest request, SandboxBox box, string[] closed) => AssertClosed(Read(request, [box.Worktree + "/allowed.txt", .. closed]), closed.Length);

    private static void AssertClosed(ProcessSandboxRequest request, SandboxBox box, string[] closed)
    {
        var sandbox = BubblewrapBox.Create();
        var plan = sandbox.PlanProcess(request);
        Assert.True(plan.IsSuccess, plan.IsError ? plan.Error.ToString() : null);
        var wrapped = sandbox.WrapProcess(plan.Value, Cat([box.Worktree + "/allowed.txt", .. closed]));
        Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.ToString() : null);
        AssertClosed(Run(wrapped.Value), closed.Length);
    }

    // A masked file reads empty through /dev/null with exit 0, so the proof is that the made-up text is never printed, and that the last 'cat' ran.
    private static void AssertClosed(string all, int count)
    {
        Assert.Contains("read0=0", all, StringComparison.Ordinal);
        Assert.Contains(AllowedText, all, StringComparison.Ordinal);
        Assert.DoesNotContain(ClosedText, all, StringComparison.Ordinal);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"read{count}="), all, StringComparison.Ordinal);
    }

    private static string Read(SandboxRequest request, string[] files)
    {
        var sandbox = BubblewrapBox.Create();
        var plan = sandbox.Plan(request);
        Assert.True(plan.IsSuccess, plan.IsError ? plan.Error.ToString() : null);
        var wrapped = sandbox.Wrap(plan.Value, Cat(files));
        Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.ToString() : null);
        return Run(wrapped.Value);
    }

    private static string[] Cat(string[] files) =>
        ["/bin/sh", "-c", string.Join("; ", files.Select(static (f, i) => string.Create(CultureInfo.InvariantCulture, $"cat '{f}'; echo \"read{i}=$?\"")))];

    private static string Run(IReadOnlyList<string> command)
    {
        var ran = new SandboxProcesses().Run(command[0], [.. command.Skip(1)], TimeSpan.FromSeconds(60));
        var all = ran.Output + ran.Error;
        Assert.True(ran.Started && !ran.TimedOut, all);
        return all;
    }
}
