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
}
