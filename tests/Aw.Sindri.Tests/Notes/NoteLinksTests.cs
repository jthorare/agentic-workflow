using System.Globalization;
using Aw.Sindri.Core.Notes;

namespace Aw.Sindri.Tests.Notes;

public sealed class NoteLinksTests
{
    private static string Show(IReadOnlyList<NoteLink> links) => string.Join('|', links.Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.Target}/{l.Alias}/{l.Heading}@{l.Start}+{l.Length}")));

    [Fact, Trait("Lane", "unit")]
    public void A_link_has_a_target_an_optional_alias_and_an_optional_heading()
    {
        const string text = "See [[Alpha]], [[Beta|the beta]] and [[Gamma#Part two]].";

        var shown = Show(NoteLinks.Parse(text));

        Assert.True(shown == "Alpha//@4+9|Beta/the beta/@15+17|Gamma//Part two@37+18", $"links were '{shown}' (Part of #3036)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_link_can_carry_a_heading_and_an_alias()
    {
        var shown = Show(NoteLinks.Parse("[[Delta#Setup|how to set up]]"));

        Assert.True(shown == "Delta/how to set up/Setup@0+29", $"links were '{shown}' (Part of #3036)");
    }

    [Fact, Trait("Lane", "unit")]
    public void Links_inside_a_code_fence_are_skipped()
    {
        var shown = Show(NoteLinks.Parse("```\n[[Hidden]]\n```\n[[Shown]]"));

        Assert.True(shown == "Shown//@19+9", $"links were '{shown}' (Part of #3036)");
    }

    [Fact, Trait("Lane", "unit")]
    public void Links_inside_inline_code_are_skipped()
    {
        var shown = Show(NoteLinks.Parse("`[[no]]` and [[yes]]"));

        Assert.True(shown == "yes//@13+7", $"links were '{shown}' (Part of #3036)");
    }

    [Fact, Trait("Lane", "unit")]
    public void Brackets_that_are_not_a_link_are_skipped()
    {
        var shown = Show(NoteLinks.Parse("[[]] and [[open and [single] and [[a\nb]]"));

        Assert.True(shown == string.Empty, $"links were '{shown}' (Part of #3036)");
    }
}
