using System.Globalization;
using System.Text.Json;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Records;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Tests.Views;
using Aw.Sindri.Tests.Workflow.Blocks.Input;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Binds <see cref="OpenPrIndexContract"/> to the real Context-backed <see cref="ContextOpenPrIndex"/> adapter.</summary>
[Lane(TestLane.Unit)]
public sealed class ContextOpenPrIndexContractTests : OpenPrIndexContract
{
    private const string ContextJson = """{"sources":{"github":{"repos":["Acme/api"]}}}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override Task<IOpenPrIndex> Trusted(params (string Pr, bool Merged)[] closed) =>
        Build(SyncPhase.Incremental, [.. closed.Select(static c => (c.Pr, new ClosedPull(c.Merged)))]);

    protected override Task<IOpenPrIndex> TrustedPulls(params (string Pr, ClosedPull Pull)[] closed) =>
        Build(SyncPhase.Incremental, closed);

    protected override Task<IOpenPrIndex> Untrusted(params (string Pr, bool Merged)[] closed) =>
        Build(SyncPhase.Recent, [.. closed.Select(static c => (c.Pr, new ClosedPull(c.Merged)))]);

    private static async Task<IOpenPrIndex> Build(SyncPhase phase, (string Pr, ClosedPull Pull)[] closed)
    {
        var harness = new ViewsHarness();
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Repos: [new RepoEntry("api", "/repos/api")], Context: JsonDocument.Parse(ContextJson).RootElement.Clone())).Value;
        _ = await harness.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);

        var store = new FakeRecordStore();
        RecordWrite[] writes = [.. closed.Select(static c =>
        {
            _ = BoardPr.TryParse(c.Pr, out _, out var number);
            return RecordSamples.Write(RecordSamples.Record(string.Create(CultureInfo.InvariantCulture, $"github:pr/Acme/api/{number}"), source: RecordSamples.Github) with
            {
                Kind = RecordKind.Pr,
                State = c.Pull.Merged ? RecordState.Merged : RecordState.Closed,
                Audience = AudienceKey.From("repo:Acme/api"),
                Pull = c.Pull.HeadSha is null ? null : new PullFacts([], c.Pull.HeadSha, []),
            }, "body");
        })];
        _ = (await store.Commit(new RecordBatch(RecordSamples.Github, writes, [], new SyncPosition(SourceCursor.From("1"), phase, BackfillCursor: null), RecordSamples.Now), Token)).Value;
        return new ContextOpenPrIndex(harness.Slice.Profiles, EngineProxy.Of(new StoreContext(store)));
    }
}
