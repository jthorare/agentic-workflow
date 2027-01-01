using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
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

        var made = await Run(apps, checks, script);

        var finding = ProofRules.Decide(made.Runs);
        TestContext.Current.TestOutputHelper?.WriteLine($"{finding.Verdict}: {finding.Reason}");
        Assert.Equal(verdict, finding.Verdict);
        Assert.DoesNotContain("model", finding.Reason, StringComparison.Ordinal);
        Assert.NotEmpty(made.Pictures);
    }

    [Theory]
    [InlineData(500, "<button data-testid=\"save\">Oops</button><p data-testid=\"note\"></p>", "answered 500")]
    [InlineData(200, "<script>document.body.innerHTML = ''; throw new Error('render');</script>", "crashed")]
    public async Task A_page_that_answers_with_an_error_or_crashes_is_never_the_fault(int status, string body, string why)
    {
        var binary = Environment.GetEnvironmentVariable("AW_UI_EVIDENCE_BIN");
        Assert.SkipWhen(string.IsNullOrEmpty(binary), "AW_UI_EVIDENCE_BIN names no ui-evidence");
        await using var before = await StatusPage.Start(status, "<!doctype html><title>Sample</title><body>" + body);
        using var after = App(Repaired);
        var checks = new UiEvidenceProofChecks(new FakeSindriHome(_home.Path), binary, new ProcessToolRunner(), new PassThroughScrubber());
        const string Script = """{"route":"/","role":"visitor","viewports":["desktop"],"steps":[{"action":"goto","target":"/","expectedState":{"kind":"url-path","path":"/"}},{"action":"press","key":"Escape","expectedState":{"kind":"testid-visible","testId":"never"}}]}""";

        var made = await Run(new FakeProofApps().At(_old, before.Address).At(_new, after.BaseUri), checks, Script);

        var finding = ProofRules.Decide(made.Runs);
        TestContext.Current.TestOutputHelper?.WriteLine($"{finding.Verdict}: {finding.Reason}");
        Assert.Equal(ProofVerdict.CantTell, finding.Verdict);
        Assert.Contains(why, finding.Reason, StringComparison.Ordinal);
    }

    private async Task<ProofRuns> Run(IProofApps apps, IProofChecks checks, string script)
    {
        var ct = TestContext.Current.CancellationToken;
        using var store = new FileProofStore(new FakeSindriHome(_home.Path));
        var check = FrozenProofCheck.Of(BoardCardId.From("crd-sample"), script, KnownInstants.Epoch, "agent");
        _ = (await store.Freeze(check, ct)).Value;
        return (await new ProofRunner(apps, checks, store, new FakeJobContextAccessor()).Run("/repos/sample", check, new ProofCommitPair(_old, _new), ct)).Value;
    }

    private static LoopbackFileServer App(string onSave) => new(new Dictionary<string, byte[]>(StringComparer.Ordinal)
    {
        ["/"] = Encoding.UTF8.GetBytes($"""<!doctype html><title>Sample</title><button data-testid="save" onclick="{onSave}">Save</button><p data-testid="note"></p>"""),
    });
}
