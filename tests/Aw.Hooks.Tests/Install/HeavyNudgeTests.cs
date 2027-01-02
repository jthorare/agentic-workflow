using System.Diagnostics;
using System.Globalization;
using Aw.Hooks.Features.Protocol.Pipeline;

namespace Aw.Hooks.Tests.Install;

/// <summary>heavy-nudge names a job type that scripts/heavy.sh must agree with. The command forms are in config/hooks/tests/heavy-nudge.test.sh.</summary>
public sealed class HeavyNudgeTests
{
    private static readonly string[][] _commands =
    [
        ["dotnet", "build"], ["dotnet", "build", "A.csproj"], ["dotnet", "build", "A.slnx"], ["/usr/bin/dotnet", "restore", "A.csproj"],
        ["dotnet", "test"], ["dotnet", "test", "--project", "tests/A"], ["dotnet", "test", "--project=tests/A", "--no-build"], ["dotnet", "test", "--solution", "A.slnx"],
        ["dotnet", "publish", "A.csproj"], ["dotnet", "pack"], ["dotnet", "format"], ["dotnet", "run", "--project", "A"], ["dotnet", "run", "--project", "src/Aw.Evidence.Host"],
        ["dotnet", "build", "src/Aw.Evidence.Host/Aw.Evidence.Host.csproj"], ["xcodebuild", "-scheme", "A"], ["xcrun", "simctl", "boot"], ["bash", "scripts/ios-sim.sh"],
        ["npx", "playwright", "test"], ["ui-evidence", "run"], ["bash", "scripts/ci/bash-tests.sh"], ["bash", "scripts/tests/ios-sim.test.sh"], ["ls"],
    ];

    private static string HeavyConfig()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "AgenticWorkflow.slnx")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder.FullName, "config", "lib", "heavy-config.sh");
    }

    private static async Task<string> Bash(string script, string[] words)
    {
        var start = new ProcessStartInfo("bash") { RedirectStandardOutput = true, UseShellExecute = false, ArgumentList = { "-c", ". \"$1\"; shift; " + script, "_", HeavyConfig() } };
        foreach (var word in words)
        {
            start.ArgumentList.Add(word);
        }

        using var process = Process.Start(start)!;
        return (await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken)).Trim();
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_job_type_is_the_one_heavy_picks()
    {
        foreach (var words in _commands)
        {
            Assert.Equal((string.Join(' ', words), await Bash("heavy_classify_cmd \"$@\"", words)), (string.Join(' ', words), HeavyCommands.Classify(words)));
        }
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("-m")]
    [InlineData("-m:8")]
    [InlineData("-M=8")]
    [InlineData("-m", "8")]
    [InlineData("-m", "8x")]
    [InlineData("/maxcpucount:08")]
    [InlineData("--maxCpuCount=x")]
    [InlineData("-m:4", "-m")]
    [InlineData("--", "-m:16")]
    [InlineData("-mfoo")]
    [InlineData("--help", "-m:9")]
    public async Task The_cpu_flag_is_read_the_way_heavy_reads_it(params string[] flags)
    {
        string[] words = ["dotnet", "build", .. flags];
        var bash = await Bash("heavy_scan_msbuild_m \"$@\"; [ -n \"$HEAVY_M_SKIP\" ] || printf '%s|%s' \"$HEAVY_M_ARG\" \"$HEAVY_M_VAL\"", words);

        Assert.Equal(bash is "" ? "|" : bash, HeavyCommands.MaxCpu(words) is var (text, value) ? string.Create(CultureInfo.InvariantCulture, $"{text}|{value}") : "|");
    }
}
