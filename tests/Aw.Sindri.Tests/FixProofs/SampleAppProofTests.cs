using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>
/// The rule on a small app with a planted fault, with the real ui-evidence and its browser (issue 7049): its Save button shows nothing. Only the runner is a stand-in: each commit's page is
/// served as it would be after that commit. Skips unless AW_UI_EVIDENCE_BIN names the binary.
/// </summary>
[Lane(TestLane.Heavy)]
public sealed class SampleAppProofTests : IDisposable
{
    private const string Broken = "";
    private const string Repaired = "document.querySelector('[data-testid=note]').textContent = 'Saved';";
    private const string ShowsTheFault = """{"action":"click","target":"save","expectedState":{"kind":"text-visible","text":"Saved"}}""";
    private const string AlwaysGreen = """{"action":"click","target":"save","expectedState":{"kind":"testid-visible","testId":"save"}}""";
    private const string NoSuchButton = """{"action":"click","target":"store","expectedState":{"kind":"text-visible","text":"Saved"}}""";

    private static readonly string _old = new('a', 40);
    private static readonly string _new = new('b', 40);
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    [Theory]
    [InlineData(Repaired, ShowsTheFault, "/", ProofVerdict.Fixed)]
    [InlineData(Broken, ShowsTheFault, "/", ProofVerdict.StillThere)]
    [InlineData(Repaired, AlwaysGreen, "/", ProofVerdict.NeverFailed)]
    [InlineData(Repaired, NoSuchButton, "/", ProofVerdict.CantTell)]
    [InlineData(Repaired, ShowsTheFault, "/gone", ProofVerdict.CantTell)]
    public async Task Only_a_repair_that_works_is_fixed(string repair, string step, string page, ProofVerdict verdict)
    {
        var binary = Environment.GetEnvironmentVariable("AW_UI_EVIDENCE_BIN");
        Assert.SkipWhen(string.IsNullOrEmpty(binary), "AW_UI_EVIDENCE_BIN names no ui-evidence");
        using var before = App(Broken);
        using var after = App(repair);
        var apps = new FakeProofApps().At(_old, before.BaseUri).At(_new, after.BaseUri);
        var checks = new UiEvidenceProofChecks(new FakeSindriHome(_home.Path), binary, new ProcessToolRunner(), new PassThroughScrubber());
        var script = $$$"""{"route":"/","role":"visitor","viewports":["desktop"],"steps":[{"action":"goto","target":"{{{page}}}","expectedState":{"kind":"testid-visible","testId":"save"}},{{{step}}}]}""";
        Assert.Null(ProofScript.Problem(script));

        var made = (await new ProofRunner(apps, checks, new FakeJobContextAccessor()).Run("/repos/sample", script, new ProofCommitPair(_old, _new), TestContext.Current.CancellationToken)).Value;

        var finding = ProofRules.Decide(made.Runs);
        TestContext.Current.TestOutputHelper?.WriteLine($"{finding.Verdict}: {finding.Reason}");
        Assert.Equal(verdict, finding.Verdict);
        Assert.DoesNotContain("model", finding.Reason, StringComparison.Ordinal);
        Assert.NotEmpty(made.Pictures);
    }

    private static LoopbackFileServer App(string onSave) => new(new Dictionary<string, byte[]>(StringComparer.Ordinal)
    {
        ["/"] = Encoding.UTF8.GetBytes($"""<!doctype html><title>Sample</title><button data-testid="save" onclick="{onSave}">Save</button><p data-testid="note"></p>"""),
    });
}
