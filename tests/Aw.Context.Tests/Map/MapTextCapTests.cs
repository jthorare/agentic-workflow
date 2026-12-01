using Aw.Context.Core.Map;
using Aw.Context.Core.Results;
using Aw.Context.Testing.Engine;
using Aw.Kernel.Testing;

namespace Aw.Context.Tests.Map;

/// <summary>A label's scrub runs before its cut (#4674): a secret that starts before character 200 and ends after it never leaves as a fragment.</summary>
[Lane(TestLane.Unit)]
public sealed class MapTextCapTests
{
    private static readonly string _label = new string('a', 190) + FakeScrubber.Secret;

    private static MapText Text() => new(new FakeScrubberFactory().For([]).Value, FencePolicy.Clean);

    [Fact]
    public void Label_scrubs_a_secret_across_character_200_before_it_cuts()
    {
        var written = Text().Label(_label, Trust.Trusted);

        Assert.DoesNotContain("FAKE", written, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET", written, StringComparison.Ordinal);
    }

    [Fact]
    public void Cleaned_scrubs_a_secret_across_character_200_before_it_cuts()
    {
        var written = Text().Cleaned(_label, singleLine: true);

        Assert.DoesNotContain("FAKE", written, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET", written, StringComparison.Ordinal);
    }
}
