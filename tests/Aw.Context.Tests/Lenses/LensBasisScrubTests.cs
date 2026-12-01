using System.Text.Json;
using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Extract;
using Aw.Context.Testing.Graph;
using Aw.Kernel.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Lenses;

/// <summary>A lens basis carries the scrubber its reader was given (#4669): the type has no way to build one without a scrub, and the reader sets it from the ask.</summary>
[Lane(TestLane.Unit)]
public sealed class LensBasisScrubTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_basis_read_for_a_service_carries_the_scrub_it_was_asked_with()
    {
        ContextRepoName name = ContextRepoName.From("api");
        FakeRepoReader repos = new(new ContextRepo(name, "/work/api"), "0a1b2c3d4e5f60718293a4b5c6d7e8f901234567", new Dictionary<string, string>());
        LensBasisReader reader = new(repos, new FakeTimeProvider());
        GraphSnapshot graph = new GraphBuilder().Node("feature:a", "Tabs").Build();
        MapVersion version = new(1, name, Commit: null, KeyVersion: 1, DateTimeOffset.UnixEpoch, MapVersionStatus.Current);
        VisibleMap map = new(new MapSnapshot(version, graph, []), graph);
        ContextSettings settings = SettingsReader.Read(JsonDocument.Parse("{}").RootElement.Clone()).Value;
        ContextScope scope = new(Settings: null, [], new ContextCaller(ContextCallerKind.Session, name, ContextClient.Http));
        AnchorScrub scrub = new MapText(new FakeScrubberFactory().For([]).Value).Anchors;

        LensBasis basis = await reader.For(new BasisAsk(map, settings, scope, Draft: false, scrub), Ct);

        Assert.Same(scrub, basis.Scrub);
        Assert.DoesNotContain(FakeScrubber.Secret, basis.Scrub.Label("Tabs " + FakeScrubber.Secret), StringComparison.Ordinal);
    }
}
