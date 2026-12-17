using Aw.Sindri.Core.Health;

namespace Aw.Sindri.Tests.WriteSelfHealDraft;

/// <summary>The pure half of a draft: the name and the text.</summary>
public sealed class SelfHealDraftTests
{
    [Fact, Trait("Lane", "unit")]
    public void Line_ends_and_trailing_blanks_do_not_change_the_name() =>
        Assert.Equal(SelfHealDraft.Name("a\nb"), SelfHealDraft.Name("a  \r\nb\n\n"));

    [Fact, Trait("Lane", "unit")]
    public void The_fence_is_longer_than_any_backtick_run_in_the_failure()
    {
        var body = SelfHealDraft.Body("before\n````\nafter");

        Assert.Contains("\n`````\nbefore\n````\nafter\n`````\n", body, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_draft_says_it_was_never_posted() =>
        Assert.Contains("nothing posted it", SelfHealDraft.Body("x"), StringComparison.Ordinal);
}
