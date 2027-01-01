using System.Runtime.Versioning;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Graph.Ops;

/// <summary>The script that decides whether a board may close, with stand-ins for sindri, gh and git: it needs the post-ship audit with live delivery, sprawl and speed.</summary>
[UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class BoardCloseCheckTests : IDisposable
{
    private const string Live = """{"metric":"Live delivery","kind":"objective","shape":"metricDelta","before":"not proven","after":"works live"}""";
    private const string Sprawl = """{"metric":"Sprawl","kind":"objective","shape":"metricDelta","before":"7 findings","after":"0 findings"}""";
    private const string Perf = """{"metric":"Perf: search p95","kind":"objective","shape":"metricDelta","before":"410","after":"95"}""";
    private const string Work = """{"card":"crd_1","cardTitle":"PR 1: Search","primaryPr":"acme/shop#1"}""";
    private const string Audit = """{"card":"crd_9","cardTitle":"Post-Ship Perf & Sprawl Audit","primaryPr":"acme/shop#2"}""";

    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    [Fact]
    public void A_board_with_every_card_and_the_whole_audit_proven_may_close()
    {
        var run = Check($"{Work},{Audit}", $"{Live},{Sprawl},{Perf}");

        Assert.True(run.ExitCode == 0, run.Error);
        Assert.Contains("2 cards proven and 2 pull requests merged", run.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Work, Live + "," + Sprawl + "," + Perf, "no card 'Post-Ship Perf & Sprawl Audit'")]
    [InlineData(Work + "," + Audit, Sprawl + "," + Perf, "'Live delivery'")]
    [InlineData(Work + "," + Audit, Live + "," + Perf, "'Sprawl'")]
    [InlineData(Work + "," + Audit, Live + "," + Sprawl, "'Perf'")]
    [InlineData(Work + "," + Audit, "", "'Live delivery'")]
    public void A_board_without_a_part_of_the_audit_stays_open_and_the_part_is_named(string cards, string outcomes, string named)
    {
        var run = Check(cards, outcomes);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains(named, run.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0 findings", "2 findings", "'Sprawl'")]
    [InlineData("0 findings", "0.5 findings", "'Sprawl'")]
    [InlineData("\"Perf: search p95\",\"kind\":\"objective\",\"shape\":\"metricDelta\"", "\"Perf: search p95\",\"kind\":\"objective\",\"shape\":\"invariant\"", "'Perf'")]
    [InlineData("\"Live delivery\",\"kind\":\"objective\"", "\"Live delivery\",\"kind\":\"subjective\"", "'Live delivery'")]
    public void A_part_that_does_not_show_its_result_does_not_count(string good, string bad, string named)
    {
        var run = Check($"{Work},{Audit}", $"{Live},{Sprawl},{Perf}".Replace(good, bad, StringComparison.Ordinal));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains(named, run.Error, StringComparison.Ordinal);
    }

    private ToolRun Check(string cards, string outcomes)
    {
        File.WriteAllText(Path.Combine(_home.Path, "board.json"), $$"""{"provenCount":2,"unprovenCount":0,"staleCount":0,"subjectivePendingCount":0,"outcomes":[{{cards}}]}""");
        File.WriteAllText(Path.Combine(_home.Path, "proof.json"), $$$"""{"proof":{"outcomes":[{{{outcomes}}}]}}""");
        Program("sindri", $"case \"$*\" in 'board outcomes'*) cat '{_home.Path}/board.json';; *) cat '{_home.Path}/proof.json';; esac");
        Program("gh", "echo MERGED");
        Program("git", "case \"$1\" in rev-parse) echo aaa;; esac");
        var command = BoardProofTemplates.For("shop", "/work/shop").Single(static t => t.Stage == BoardProofTemplates.Close).Spec
            .Nodes.Single(static n => n.Type == "command_gate").Config["command"]!.AsArray();   // why: the template always has the command
        var path = _home.Path + ":" + Environment.GetEnvironmentVariable("PATH");
        return new ProcessToolRunner().Run("/bin/bash", ["-c", command[2]!.GetValue<string>(), "_", "brd_1"], TimeSpan.FromSeconds(30),   // why: the script is its third word
            new ToolRunOptions(Environment: new Dictionary<string, string?>(StringComparer.Ordinal) { ["PATH"] = path }), TestContext.Current.CancellationToken);
    }

    private void Program(string name, string body)
    {
        var file = Path.Combine(_home.Path, name);
        File.WriteAllText(file, "#!/bin/bash\n" + body + "\n");
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
