using System.Text.Json.Nodes;
using Aw.Evidence.Core.Images;
using Aw.Evidence.Core.Judging;
using Aw.Evidence.Core.Scripts;
using Aw.Evidence.Features.RunScript;
using Aw.Evidence.Testing;

namespace Aw.Evidence.Tests.RunScript;

public sealed class SindriPackTests
{
    private const string Folder = "/proof";

    private static readonly string _head = new('a', 40);

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_screen_and_a_redesigned_one_pass_and_share_one_pack()
    {
        var harness = Judged(VisualDecision.LooksRight, VisualDecision.LooksRight);
        _ = harness.Files.With("/baselines/home.png", harness.Codec.Encode(RgbaImage.Filled(8, 8, 0x000000FF)));

        var first = await Run(harness, "settings", "/baselines/settings.png");
        var second = await Run(harness, "home", "/baselines/home.png");

        Assert.True(first.VisualRedesignPassed() && second.VisualRedesignPassed());
        var pack = await Pack(harness);
        Assert.Equal(("PASS", "crd-a", _head), (pack["verdict"]!.GetValue<string>(), pack["card_id"]!.GetValue<string>(), pack["head"]!.GetValue<string>()));
        var screens = pack["visuals"]!.AsArray();
        Assert.Equal(["settings", "home"], screens.Select(static s => s!["baselineKey"]!.GetValue<string>()), StringComparer.Ordinal);
        Assert.Null(screens[0]!["diffScore"]);
        Assert.True(screens[1]!["diffScore"]!.GetValue<double>() > 0.5);
        Assert.Equal(2, pack["outcomes"]!.AsArray().Count);
        Assert.True((await harness.Files.ReadAsync(Folder + "/visual-home-before.png", Token)).IsSuccess);
        Assert.True((await harness.Files.ReadAsync(Folder + "/visual-settings-before.png", Token)).IsError);
        Assert.True((await harness.Files.ReadAsync(Folder + "/after.png", Token)).IsSuccess);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_screen_that_looks_wrong_fails_the_pack_until_it_runs_again_and_passes()
    {
        var harness = Judged(VisualDecision.LooksOff, VisualDecision.LooksRight);

        var wrong = await Run(harness, "home", "/baselines/home.png");
        Assert.False(wrong.VisualRedesignPassed() || wrong.VisualNotJudged());
        Assert.Equal("FAIL", (await Pack(harness))["verdict"]!.GetValue<string>());

        _ = await Run(harness, "home", "/baselines/home.png", cache: "/cache/second.json");
        var pack = await Pack(harness);
        Assert.Equal("PASS", pack["verdict"]!.GetValue<string>());
        _ = Assert.Single(pack["visuals"]!.AsArray());
        _ = Assert.Single(pack["outcomes"]!.AsArray());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_screen_nobody_judged_says_neither()
    {
        var harness = Judged();
        harness.Judge = FakeJudge.Unavailable;

        var summary = await Run(harness, "home", "/baselines/home.png");

        Assert.True(summary.VisualNotJudged());
        Assert.False(summary.VisualRedesignPassed());
        Assert.Equal("unchecked", (await Pack(harness))["visuals"]![0]!["judgeVerdict"]!.GetValue<string>());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_baseline_that_is_not_there_is_still_an_error_unless_the_caller_allows_it()
    {
        var harness = Judged(VisualDecision.LooksRight);

        var run = await harness.Run(A.RunScriptRequest().WithBaseline("/baselines/typo.png").Build());

        Assert.True(run.IsError);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static RunScriptHarness Judged(params VisualDecision[] says)
    {
        var harness = new RunScriptHarness { Judge = new FakeJudge().Critiques([.. says.Select(static d => new VisualVerdict(d, [], Usage: null))]) };
        harness.Page.Screenshot = harness.Codec.Encode(RgbaImage.Filled(8, 8, 0xFFFFFFFF));
        _ = harness.WithScript(A.Script().WithStep(ScriptBuilder.Goto("/home")).In(ViewportKind.Desktop).Build());
        return harness;
    }

    private static async Task<Core.Runs.RunSummary> Run(RunScriptHarness harness, string key, string baseline, string? cache = null)
    {
        var request = A.RunScriptRequest().WithBaseline(baseline).WithCache(cache ?? ("/cache/" + key + ".json")).Build() with
        {
            BaselineMayBeMissing = true,
            SindriPack = new SindriPackTarget(Folder, key, "crd-a", _head),
        };
        return (await harness.Run(request)).Value.Summary;
    }

    private static async Task<JsonObject> Pack(RunScriptHarness harness) =>
        JsonNode.Parse((await harness.Files.ReadAsync(Folder + "/pack.json", Token)).Value)!.AsObject();
}
