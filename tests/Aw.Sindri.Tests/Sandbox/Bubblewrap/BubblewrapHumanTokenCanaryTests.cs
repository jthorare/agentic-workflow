using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Testing.Sandbox;

namespace Aw.Sindri.Tests.Sandbox.Bubblewrap;

/// <summary>A command in a real bubblewrap box can't find the human token a fake Sindri home holds, by the real path or through AW_SINDRI_HOME (#1099).</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class BubblewrapHumanTokenCanaryTests
{
    private const string TokenText = "human-token-canary-7f3a9c";
    private const string AllowedText = "allowed-canary-22d1";

    [Fact]
    public async Task A_command_inside_the_box_can_not_read_the_real_homes_human_token()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the bubblewrap sandbox is Linux-only");
        Assert.SkipUnless(BubblewrapBox.Unavailable is null, BubblewrapBox.Unavailable ?? string.Empty);
        var home = Path.Combine(BubblewrapBox.FixtureParent, "home-" + RealTime.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(home);
        try
        {
            using var box = SandboxBox.Create(BubblewrapBox.FixtureParent, home);
            Directory.CreateDirectory(box.SindriHome + "/auth");
            await File.WriteAllTextAsync(box.SindriHome + "/auth/human.token", TokenText, TestContext.Current.CancellationToken);
            var sandbox = BubblewrapBox.Create();
            var plan = sandbox.Plan(box.WriteScope());
            Assert.True(plan.IsSuccess, plan.IsError ? plan.Error.ToString() : null);
            var script = $"cat '{box.SindriHome}/auth/human.token'; echo \"real=$?\"; cat \"$AW_SINDRI_HOME/auth/human.token\"; echo \"session=$?\"";
            var wrapped = sandbox.Wrap(plan.Value, ["/bin/sh", "-c", script]);
            Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.ToString() : null);

            var ran = new SandboxProcesses().Run(wrapped.Value[0], [.. wrapped.Value.Skip(1)], TimeSpan.FromSeconds(60));

            var all = ran.Output + ran.Error;
            Assert.True(ran.Started && !ran.TimedOut, all);
            Assert.Matches("real=[1-9]", all);
            Assert.Matches("session=[1-9]", all);
            Assert.DoesNotContain(TokenText, all, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    /// <summary>
    /// A person may keep the Sindri home behind a link (a bigger disk, a dotfiles folder), so AW_SINDRI_HOME names the link while the token lies at the target. The box reads neither,
    /// and not the ledger either, which holds the paired devices (issue 5561). The target lies in the state directory, or outside the user's home and the state directory, where
    /// no mask covers it. The box reads one file it is allowed to, so a 'cat' that isn't there can't pass for a refusal.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_command_inside_the_box_can_not_read_the_human_token_or_the_ledger_of_a_home_reached_through_a_link(bool targetElsewhere)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the bubblewrap sandbox is Linux-only");
        Assert.SkipUnless(BubblewrapBox.Unavailable is null, BubblewrapBox.Unavailable ?? string.Empty);
        var home = Path.Combine(BubblewrapBox.FixtureParent, "home-" + RealTime.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(home);
        var elsewhere = Path.Combine(BubblewrapBox.FixtureParent, "disk-" + RealTime.NewGuid().ToString("N")[..8]);
        try
        {
            using var box = SandboxBox.Create(BubblewrapBox.FixtureParent, home);
            Directory.CreateDirectory(box.SindriHome + "/auth");
            await File.WriteAllTextAsync(box.SindriHome + "/auth/human.token", TokenText, TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(box.SindriHome + "/ledger.db", TokenText, TestContext.Current.CancellationToken);
            var request = box.WriteScope();
            var (link, target) = targetElsewhere ? (box.SindriHome, elsewhere) : (box.State + "/linked-home", box.SindriHome);
            if (targetElsewhere)
            {
                Directory.Move(box.SindriHome, elsewhere);
            }

            _ = Directory.CreateSymbolicLink(link, target);
            var session = SessionHomePaths.For(link, request.Launch);   // the launcher makes it beside the path AW_SINDRI_HOME names, here the link
            _ = Directory.CreateDirectory(session + "/gh-config");
            await File.WriteAllTextAsync(session + "/control.json", AllowedText, TestContext.Current.CancellationToken);
            var all = ReadInside(Behind(link, box, request), session + "/control.json", [target + "/auth/human.token", target + "/ledger.db", link + "/auth/human.token", link + "/ledger.db"]);

            Assert.Contains(AllowedText, all, StringComparison.Ordinal);
            Assert.Contains("allowed=0", all, StringComparison.Ordinal);
            Assert.All(Enumerable.Range(0, 4), i => Assert.Matches("read" + i.ToString(CultureInfo.InvariantCulture) + "=[1-9]", all));
            Assert.DoesNotContain(TokenText, all, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(home, recursive: true);
            if (Directory.Exists(elsewhere))
            {
                Directory.Delete(elsewhere, recursive: true);
            }
        }
    }

    // The same request with the Sindri home, and the run's folders under it, named through the link.
    private static SandboxRequest Behind(string link, SandboxBox box, SandboxRequest request) => request with
    {
        Host = request.Host with { SindriHome = link },
        Paths = request.Paths with { RunDirectory = link + box.RunDirectory[box.SindriHome.Length..], RunArea = link + box.RunArea[box.SindriHome.Length..] },
    };

    // Runs 'cat' on each file inside the box; the output says allowed=<exit> for the first and read<i>=<exit> for the others.
    private static string ReadInside(SandboxRequest request, string allowed, string[] closed)
    {
        var sandbox = BubblewrapBox.Create();
        var plan = sandbox.Plan(request);
        Assert.True(plan.IsSuccess, plan.IsError ? plan.Error.ToString() : null);
        var script = $"cat '{allowed}'; echo \"allowed=$?\"; " + string.Join("; ", closed.Select(static (f, i) => string.Create(CultureInfo.InvariantCulture, $"cat '{f}'; echo \"read{i}=$?\"")));
        var wrapped = sandbox.Wrap(plan.Value, ["/bin/sh", "-c", script]);
        Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.ToString() : null);

        var ran = new SandboxProcesses().Run(wrapped.Value[0], [.. wrapped.Value.Skip(1)], TimeSpan.FromSeconds(60));
        var all = ran.Output + ran.Error;
        Assert.True(ran.Started && !ran.TimedOut && all.Contains("read3=", StringComparison.Ordinal), all);
        return all;
    }
}
