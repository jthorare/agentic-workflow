using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>A card that needs a look (a source in backoff) turns the top bar pill and the System heading amber: they never say Healthy beside an amber sentence (#4010).</summary>
[Lane(TestLane.Unit)]
public sealed class CardLookHeadlineTests
{
    private const string Flagged = """{"source":"linear","phase":"live","usable":false,"complete":false,"lastSync":null,"lastCode":"SND-CONTEXT-071","pull":"backoff","records":0,"lastCommit":null,"needsLook":true}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<SystemTestHarness> Flag(SystemTestHarness harness)
    {
        harness.Server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"sources":[{{Flagged}}]}""");
        await harness.Vm.ContextIndex.Refresh(A.Record().Url, Token);
        return harness;
    }

    [Fact]
    public async Task A_flagged_card_turns_the_pill_and_heading_to_Degraded_with_the_amber_mark()
    {
        var system = new SystemTestHarness();
        await system.Show(A.Status() with { Health = new HealthView("healthy", []) });

        _ = await Flag(system);

        Assert.Equal((Labels.HealthWord("degraded"), StateGlyph.Warning, false), (system.Vm.Pill.Word, system.Vm.Pill.Glyph, system.Vm.Pill.IsHealthy));
        Assert.Equal("Something needs a look: context index.", system.Vm.Sentence);
        Assert.True(system.Vm.ToneWarn);
    }

    [Fact]
    public async Task The_Control_plane_card_keeps_Healthy_when_only_a_card_needs_a_look()
    {
        var system = new SystemTestHarness();
        await system.Show(A.Status() with { Health = new HealthView("healthy", []) });

        _ = await Flag(system);

        Assert.Equal(Labels.HealthWord("healthy"), system.Vm.Pill.ProcessWord, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_flagged_source_gives_one_problem_line_with_its_code_and_words()
    {
        var system = new SystemTestHarness();
        await system.Show(A.Status() with { Health = new HealthView("healthy", []) });
        var words = Flagged.Replace("\"needsLook\":true", "\"needsLook\":true,\"lookWords\":\"linear: retrying in 29 min (SND-CONTEXT-071)\"", StringComparison.Ordinal);
        system.Server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"sources":[{{words}}]}""");

        await system.Vm.ContextIndex.Refresh(A.Record().Url, Token);

        var line = Assert.Single(system.Vm.ProblemLines);
        Assert.Equal(("SND-CONTEXT-071", "linear: retrying in 29 min", StateGlyph.Warning), (line.Code, line.Text, line.Glyph));
        Assert.True(system.Vm.HasProblemLines);
    }

    [Fact]
    public async Task A_flagged_source_without_look_words_reads_its_state_and_last_code()
    {
        var system = new SystemTestHarness();
        await system.Show(A.Status() with { Health = new HealthView("healthy", []) });

        _ = await Flag(system);

        var line = Assert.Single(system.Vm.ProblemLines);
        Assert.Equal(("SND-CONTEXT-071", "linear: retrying in 1 min"), (line.Code, line.Text));
    }

    [Fact]
    public async Task Each_flagged_source_gets_its_own_line()
    {
        var system = new SystemTestHarness();
        await system.Show(A.Status() with { Health = new HealthView("healthy", []) });
        var other = Flagged.Replace("\"linear\"", "\"slack\"", StringComparison.Ordinal);
        system.Server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"sources":[{{Flagged}},{{other}}]}""");

        await system.Vm.ContextIndex.Refresh(A.Record().Url, Token);

        Assert.Equal(["linear", "slack"], system.Vm.ProblemLines.Select(l => l.Text.Split(':')[0]));
    }

    [Fact]
    public async Task No_flagged_card_means_no_problem_line()
    {
        var system = new SystemTestHarness();
        await system.Show(A.Status() with { Health = new HealthView("healthy", []) });

        Assert.False(system.Vm.HasProblemLines);
    }
}
