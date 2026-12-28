using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.AttachArtifact;
using Aw.Sindri.Host.Forge;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.AttachArtifact;

/// <summary>The attach path end to end over the forge package's file-backed forge: a real SVG on disk, the posted comment read back, and the second run posting nothing.</summary>
[Lane(TestLane.Integration)]
public sealed class AttachArtifactFileForgeTests : IDisposable
{
    private readonly DirectoryInfo _state = Directory.CreateTempSubdirectory("aw-attach-forge-");

    public void Dispose() => _state.Delete(recursive: true);

    [Fact]
    public async Task A_real_svg_is_posted_once_and_a_second_run_posts_nothing()
    {
        var cancel = TestContext.Current.CancellationToken;
        var forge = ForgeAdapters.Create(new ForgeSettings("file", ["forge.test"]), name => name == "AW_STATE_DIR" ? _state.FullName : null, TimeProvider.System).Value;
        var pulls = new ForgePullRequests(forge);
        var opened = (await pulls.Open(new OpenPull(new PullRepo("forge.test", "acme", "widgets"), "feat/x", "main", new string('a', 40), "T", "B", Draft: false, Marker: null), cancel)).Value;
        var path = Path.Combine(_state.FullName, "flow.svg");
        await File.WriteAllTextAsync(path, "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"><script>alert(1)</script><rect width=\"4\" height=\"4\"/></svg>", cancel);
        var caller = new CallerContext(CallerClass.Human, Terminal: true, "owner", CommandId.From(new Guid(1, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1])), CorrelationId.From(new Guid(2, 0, 0, [0, 0, 0, 0, 0, 0, 0, 2])), Repo: null);
        var service = new AttachArtifactService(new FixedCallerContextAccessor(caller), pulls, new PassThroughScrubber());
        var request = new AttachArtifactRequest(opened.Link, Repo: null, [new AttachedFile("flow.svg", Convert.ToBase64String(await File.ReadAllBytesAsync(path, cancel)))]);

        var first = await service.Handle(request, cancel);
        var second = await service.Handle(request, cancel);

        Assert.True(first.Value.Posted);
        Assert.False(second.Value.Posted);
        var comments = (await pulls.Threads(opened.Link, cancel)).Value.Where(t => t.Body.Contains("sindri-artifact:", StringComparison.Ordinal)).ToList();
        var comment = Assert.Single(comments).Body;
        Assert.Contains("<!-- sindri-artifact:" + first.Value.Marker["sindri-artifact:".Length..] + " -->", comment, StringComparison.Ordinal);
        Assert.Contains("```svg", comment, StringComparison.Ordinal);
        Assert.Contains("<rect", comment, StringComparison.Ordinal);
        Assert.DoesNotContain("alert", comment, StringComparison.Ordinal);
    }
}
