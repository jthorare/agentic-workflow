using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Missions;
using Aw.Sindri.Features.Missions;
using Aw.Sindri.Host.Missions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Missions;

[Lane(TestLane.Integration)]
public sealed class DesignStageImportTests
{
    private const string TddHtml =
        "<html><body>\n" +
        "<section id=\"roi\"><h2>ROI and data-analysis plan</h2></section>\n" +
        "<section id=\"scope\"><h2>Scope</h2><ul><li>When imported, the system shall store every stage.</li></ul></section>\n" +
        "</body></html>\n";

    private const string StatusMd =
        "# Status\n\n" +
        "Goal: Ship three-stage ferry booking lookup\n\n" +
        "## Decisions\n" +
        "| Id | Decision |\n" +
        "|---|---|\n" +
        "| D1 | Only the last 12 months are shown. |\n" +
        "| D2 | Auto-merge stays off until review receipts verify authors. |\n";

    private const string Card1 =
        "---\n" +
        "milestone: \"M1 · Core\"\n" +
        "deps:\n" +
        "writes: src/a.cs\n" +
        "size: S\n" +
        "merge_suggest: me\n" +
        "---\n" +
        "# PR 1: Core store\n\n" +
        "## Summary\n" +
        "Stores the base record. Rollback: drop table.\n\n" +
        "## Tests\n" +
        "- Core store persists records.\n\n" +
        "## Proof of Completion\n" +
        "### Objective\n" +
        "- `heavy --light dotnet test --project tests/Aw.Sindri.Tests` passes\n";

    private const string Card2 =
        "---\n" +
        "milestone: \"M2 · Read\"\n" +
        "deps: 1\n" +
        "writes: src/b.cs\n" +
        "size: S\n" +
        "merge_suggest: auto\n" +
        "---\n" +
        "# PR 2: Read query\n\n" +
        "## Summary\n" +
        "Reads records for lookup. Rollback: revert PR.\n\n" +
        "## Tests\n" +
        "- Lookup query returns records from last 12 months.\n\n" +
        "## Proof of Completion\n" +
        "### Objective\n" +
        "- `heavy --light dotnet test --project tests/Aw.Sindri.Tests` passes\n";

    private const string Card3 =
        "---\n" +
        "milestone: \"M2 · UI\"\n" +
        "deps: 1\n" +
        "writes: src/c.cs\n" +
        "size: M\n" +
        "merge_suggest: me\n" +
        "---\n" +
        "# PR 3: Lookup panel\n\n" +
        "## Summary\n" +
        "Shows history beside lookup. Rollback: hide panel.\n\n" +
        "## Tests\n" +
        "- Panel renders history rows without horizontal overflow.\n\n" +
        "## Proof of Completion\n" +
        "### Objective\n" +
        "- `verification/<run-id>/pack.json` at HEAD has verdict PASS\n" +
        "### Subjective\n" +
        "- Check desktop spacing at 1280px\n";

    private static int _sequence;

    [Fact]
    public async Task Design_with_three_cards_writes_a_list_the_import_accepts()
    {
        var temp = CreateTempPacketDir();
        try
        {
            SeedThreeStageDesign(temp);
            RunWritePacket(temp);
            var files = ReadPacketFiles(temp);

            var result = await new ImportMissionService(new MissionPlanReader(), new FakeMissionStore())
                .Handle(new("owner/repo", files, ["src/a.cs", "src/b.cs", "src/c.cs"], []), TestContext.Current.CancellationToken);

            Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : "");
            Assert.Equal(1, result.Value.Waves[StageId.From("S1")]);
            Assert.Equal(2, result.Value.Waves[StageId.From("S2")]);
            Assert.Equal(2, result.Value.Waves[StageId.From("S3")]);
            Assert.All(result.Value.Cards, static card => Assert.Equal((CardMerge.Me, null), (card.Merge, card.MergeSetBy)));
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static string CreateTempPacketDir()
    {
        var seq = Interlocked.Increment(ref _sequence);
        var name = string.Create(CultureInfo.InvariantCulture, $"aw-l50-design-{Environment.ProcessId}-{seq}");
        var path = Path.Combine(Path.GetTempPath(), name);
        Directory.CreateDirectory(Path.Combine(path, "prs"));
        return path;
    }

    private static void SeedThreeStageDesign(string root)
    {
        File.WriteAllText(Path.Combine(root, "tdd.html"), TddHtml);
        File.WriteAllText(Path.Combine(root, "status.md"), StatusMd);
        File.WriteAllText(Path.Combine(root, "prs", "pr-01.md"), Card1);
        File.WriteAllText(Path.Combine(root, "prs", "pr-02.md"), Card2);
        File.WriteAllText(Path.Combine(root, "prs", "pr-03.md"), Card3);
    }

    private static void RunWritePacket(string packetDir)
    {
        var script = Path.Combine(RepoRoot(), "skills", "system-design", "scripts", "write_packet.py");
        var start = new ProcessStartInfo("python3")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("-I");
        start.ArgumentList.Add("-B");
        start.ArgumentList.Add(script);
        start.ArgumentList.Add(packetDir);
        start.ArgumentList.Add("--slug");
        start.ArgumentList.Add("ferry-lookup");
        start.ArgumentList.Add("--title");
        start.ArgumentList.Add("Ferry booking lookup");

        using var process = Process.Start(start);
        Assert.NotNull(process);
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        var code = process.ExitCode.ToString(CultureInfo.InvariantCulture);
        Assert.True(process.ExitCode == 0, $"write_packet.py failed ({code}): {stderr}\n{stdout}");
    }

    private static Dictionary<string, string> ReadPacketFiles(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllText, StringComparer.Ordinal);

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "AgenticWorkflow.slnx")))
        {
            folder = folder.Parent!;
        }

        return folder.FullName;
    }
}
