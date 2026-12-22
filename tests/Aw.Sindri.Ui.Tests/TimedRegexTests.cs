using System.Text.RegularExpressions;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests;

/// <summary>#5671: the few patterns that keep a time limit: running out of it is "no match", not an exception.</summary>
[Lane(TestLane.Unit)]
public sealed class TimedRegexTests
{
    // Doubles its work with each letter, so the limit always runs out.
    private static readonly string _slow = new string('a', 60) + "!";

    private static readonly TimedRegex _runsOut = new("(?=(a+)+$)a", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(20));

    [Fact]
    public void Out_of_time_is_no_match_and_leaves_the_text()
    {
        Assert.Empty(_runsOut.Matches(_slow));
        Assert.Equal(_slow, _runsOut.Replace(_slow, static _ => "b"));
    }

    [Fact]
    public void In_time_it_matches_and_replaces_as_a_regex_does()
    {
        var word = new TimedRegex("(?<!x)a", RegexOptions.CultureInvariant);

        Assert.Equal([0, 3], word.Matches("axaa").Select(static m => m.Index));
        Assert.Equal("bxab", word.Replace("axaa", static _ => "b"));
    }
}
