using System.Text;
using Aw.Evidence.Core.Ios;
using Aw.Evidence.Features.GhPublish;
using Aw.Evidence.Testing;

namespace Aw.Evidence.Tests.Ios;

public sealed class IosPublishTests
{
    private readonly IosRunHarness _run = new();
    private readonly FakeGhRunner _gh = new FakeGhRunner().WithGitData("o/n");

    private async Task<GhPublishResponse> Publish(params string[] reviewed) =>
        (await new GhPublishService(_run.Files, _gh, TestJson.Options).Handle(new GhPublishRequest(IosRunHarness.RunDirectory, "o/n", 7, Provenance: null, reviewed), TestContext.Current.CancellationToken)).Value;

    [Fact, Trait("Lane", "unit")]
    public async Task A_phone_run_publishes_every_frame_in_a_table_with_closed_beside_open()
    {
        var summary = (await _run.Run()).Value.Summary;
        string[] frames = [.. summary.Frames.Select(static f => f.Files.Frame)];

        var response = await Publish(frames);

        Assert.Equal(4, _gh.FilesAt(response.Commit!).Count);
        var comment = Encoding.UTF8.GetString(_run.Files.Files["/runs/ios-1/pr-comment.md"]);
        Assert.Contains("| Screen | Closed | Open |", comment, StringComparison.Ordinal);
        var row = Assert.Single(comment.Split('\n'), static l => l.StartsWith("| 6-home |", StringComparison.Ordinal));
        Assert.True(row.IndexOf(response.Urls[frames[0]], StringComparison.Ordinal) < row.IndexOf(response.Urls[frames[1]], StringComparison.Ordinal));
        Assert.Equal((IosPose.Closed, IosPose.Open), (summary.Frames[0].Pose, summary.Frames[1].Pose));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Nothing_is_pushed_while_a_frame_is_unreviewed()
    {
        _ = await _run.Run();

        var response = await Publish();

        Assert.Equal((true, null, 4), (response.ReviewBlocked, response.Commit, response.Unreviewed.Count));
    }
}
