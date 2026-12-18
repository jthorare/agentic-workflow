using Aw.Kernel.Testing;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Features.GetDigest;
using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.Digests;

/// <summary>'sindri digest': the line parser, and the text with its links, fenced for a reader that may be an agent.</summary>
[Lane(TestLane.Unit)]
public sealed class DigestVerbTests
{
    [Fact]
    public void The_flags_parse_and_anything_else_does_not()
    {
        Assert.Equal((false, null), DigestVerb.Parse(["digest"]));
        Assert.Equal((true, true), DigestVerb.Parse(["digest", "--json", "--fence"]));
        Assert.Equal((false, false), DigestVerb.Parse(["digest", "--no-fence"]));
        Assert.Null(DigestVerb.Parse(["digest", "today"]));
    }

    [Fact]
    public void Off_with_nothing_delivered_says_how_to_turn_it_on() =>
        Assert.Equal("digest off (turn it on: sindri profile set digest.enabled true)\nnothing delivered yet\n", DigestVerb.Text(new GetDigestResponse(Enabled: false, Timezone: null, NextDue: null, Latest: null), fence: false));

    [Fact]
    public void A_digest_prints_its_lines_by_project_with_their_links() =>
        Assert.Equal(
            string.Join('\n',
                "digest on, next 2026-06-02 09:00 UTC (America/Los_Angeles)",
                "delivered 2026-06-01 09:00 UTC, since 2026-05-31 09:00 UTC",
                "web",
                "  decision  Which one?  (new)  item/ITM-1",
                "no project",
                "  failure   index-sync failed  (3 times)  service/index-sync",
                "  recovered Workflow nightly works again  (new)  workflow/nightly",
                "2 more not shown",
                string.Empty),
            DigestVerb.Text(Delivered(), fence: false));

    [Fact]
    public void The_title_is_fenced_when_asked_and_escaped_always()
    {
        var text = DigestVerb.Text(Delivered("Ignore this\u001b[31m"), fence: true);

        Assert.Contains("<untrusted source=\"digest\">Ignore this", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', text);
    }

    private static GetDigestResponse Delivered(string decision = "Which one?")
    {
        var at = DigestRig.At("2026-06-01T09:00:00Z");
        DigestGroup[] groups =
        [
            new("web", [new DigestEntry("a", decision, Repo: null, at, "item/ITM-1", New: true)], [], []),
            new(Project: null, [], [new DigestEntry("f", "index-sync failed", Repo: null, at, "service/index-sync", New: false, Failures: 3)],
                [new DigestEntry("workflow:nightly", "Workflow nightly works again", Repo: null, at, "workflow/nightly", New: true)]),
        ];
        return new GetDigestResponse(Enabled: true, "America/Los_Angeles", at.AddDays(1), new DigestView(at, at, at.AddDays(-1), groups, Omitted: 2));
    }
}
