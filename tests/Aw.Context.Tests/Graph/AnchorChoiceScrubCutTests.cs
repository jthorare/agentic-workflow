using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Graph;
using Aw.Kernel.Testing;

namespace Aw.Context.Tests.Graph;

/// <summary>A choice's label through the answer's scrubber (#3045, #4196): the scrubber's own cap cuts a long label with "…", and a label that can't be shown gives way to the scrubbed key while the key a pick reads stays raw.</summary>
[Lane(TestLane.Unit)]
public sealed class AnchorChoiceScrubCutTests
{
    private static Func<string, string> Scrubber() => new MapText(new FakeScrubberFactory().For([]).Value).ChoiceLabel;

    [Fact]
    public void A_scrubbed_choice_label_past_the_cap_is_cut_to_the_cap_and_ends_in_an_ellipsis()
    {
        var nodes = new GraphBuilder().Node("feature:a", new string('a', 201)).Build().Nodes;

        var choice = Assert.Single(AnchorMatch.Choices(nodes, Scrubber()));

        Assert.Equal(new string('a', 199) + "…", choice.Label);
    }

    [Fact]
    public void A_label_with_a_control_character_shows_the_scrubbed_key_and_the_key_stays_raw()
    {
        const string key = "feature:" + FakeScrubber.Secret;
        var nodes = new GraphBuilder().Node(key, "bad\u0001").Build().Nodes;

        var choice = Assert.Single(AnchorMatch.Choices(nodes, Scrubber()));

        Assert.Equal("feature:[REDACTED:fake]", choice.Label);
        Assert.Equal(key, choice.Key);
    }

    [Fact]
    public void A_secret_across_character_200_is_scrubbed_before_the_cut()
    {
        var nodes = new GraphBuilder().Node("feature:a", new string('a', 190) + FakeScrubber.Secret).Build().Nodes;

        var choice = Assert.Single(AnchorMatch.Choices(nodes, Scrubber()));

        Assert.True(choice.Label.Length <= 200, "the label stays within the cap");
        Assert.DoesNotContain("FAKE", choice.Label, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET", choice.Label, StringComparison.Ordinal);
    }
}
