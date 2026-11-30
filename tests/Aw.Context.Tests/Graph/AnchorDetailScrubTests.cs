using Aw.Context.Core;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Graph;
using Aw.Kernel.Testing;

namespace Aw.Context.Tests.Graph;

/// <summary>
/// The prose detail of an anchor refusal leaves through the answer's scrubber (#4196): SND-CONTEXT-037 and -003 echo the caller's text and list keys, so a planted secret is cut from the detail,
/// while the machine lists ('candidates', 'suggestedAnchors', a choice's key) stay as stored, because a key is what the next ask anchors on. Plain text comes out as written.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class AnchorDetailScrubTests
{
    private const string SecretKey = "feature:" + FakeScrubber.Secret;

    private static AnchorScrub Scrub() => new MapText(new FakeScrubberFactory().For([]).Value).Anchors;

    private static List<string> Listed(Kernel.Error error, string name)
    {
        var member = Assert.Single(error.Extensions ?? Kernel.ErrorExtensions.Empty, m => m.Key == name);
        return [.. member.Value.EnumerateArray().Select(e => e.GetString() ?? string.Empty)];
    }

    private static List<string> ChoiceKeys(Kernel.Error error)
    {
        var member = Assert.Single(error.Extensions ?? Kernel.ErrorExtensions.Empty, m => m.Key == "choices");
        return [.. member.Value.EnumerateArray().Select(e => e.GetProperty("key").GetString() ?? string.Empty)];
    }

    [Fact]
    public void A_shared_names_detail_is_scrubbed_and_its_candidates_stay_raw()
    {
        const string shared = "Tab groups " + FakeScrubber.Secret;
        var graph = new GraphBuilder().Node("feature:a", shared).Node("feature:b", shared).Build();

        var node = AnchorMatch.Resolve(graph, shared, Scrub());

        Assert.Equal(ContextErrors.AmbiguousAnchor.Code, node.Error.Code);
        Assert.Equal("'Tab groups [REDACTED:fake]' is the name of 2 nodes: feature:a, feature:b (fix: ask by key)", node.Error.Message);
        Assert.Equal(["feature:a", "feature:b"], Listed(node.Error, "candidates"));
    }

    [Fact]
    public void An_unknown_names_detail_is_scrubbed_and_its_suggested_anchors_stay_raw()
    {
        var graph = new GraphBuilder().Node(SecretKey, "Tab groups").Build();

        var node = AnchorMatch.Resolve(graph, "tab zzz " + FakeScrubber.Secret, Scrub());

        Assert.Equal(ContextErrors.UnknownAnchor.Code, node.Error.Code);
        Assert.DoesNotContain(FakeScrubber.Secret, node.Error.Message, StringComparison.Ordinal);
        Assert.Equal([SecretKey], Listed(node.Error, "suggestedAnchors"));   // why: a scrubbed key anchors nothing on the next ask
        Assert.Equal([SecretKey], ChoiceKeys(node.Error));
    }

    [Theory]
    [InlineData("Same")]
    [InlineData("same zzz")]
    public void A_plain_detail_comes_out_as_written(string name)
    {
        var graph = new GraphBuilder().Node("feature:a", "Same").Node("feature:b", "Same").Build();

        var scrubbed = AnchorMatch.Resolve(graph, name, Scrub());
        var raw = AnchorMatch.Resolve(graph, name, AnchorScrub.None);

        Assert.True(scrubbed.IsError, "the name is shared or unknown");
        Assert.Equal(raw.Error.Message, scrubbed.Error.Message);
    }

    [Fact]
    public void No_scrub_writes_the_detail_as_stored()
    {
        const string shared = "Tab groups " + FakeScrubber.Secret;
        var graph = new GraphBuilder().Node("feature:a", shared).Node("feature:b", shared).Build();

        var node = AnchorMatch.Resolve(graph, shared, AnchorScrub.None);

        Assert.Contains(FakeScrubber.Secret, node.Error.Message, StringComparison.Ordinal);
    }
}
