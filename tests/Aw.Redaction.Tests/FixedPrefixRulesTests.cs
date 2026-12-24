namespace Aw.Redaction.Tests;

/// <summary>
/// The fixed-prefix rules (RedactionRule.FixedPrefix) are the ones safe to run on a binary file's lines: every match starts with a fixed literal and a long token, which byte noise doesn't form by chance. The
/// rules that go by shape alone (a URL with a password, a name=value pair) are not among them.
/// </summary>
[Trait("Lane", "unit")]
public sealed class FixedPrefixRulesTests
{
    private static readonly Redactor _fixed = Redactor.Default.FixedPrefixRules;

    // The trip-wire for a new or changed rule: marking one FixedPrefix moves this list, so the choice is reviewed.
    [Fact]
    public void The_fixed_prefix_rules_are_the_key_formats_that_start_with_a_literal() =>
        Assert.Equal(
            ["private-key", "anthropic-key", "openai-key", "aws-access-key", "github-token", "slack-token", "slack-app-token", "stripe-key", "google-api-key", "linear-key", "google-oauth-token"],
            _fixed.RuleIds);

    // A fixed-prefix rule's gate is its prefix: one clause of literals compared as written, each three characters or longer.
    [Fact]
    public void Every_fixed_prefix_rule_is_gated_by_exact_literals_of_three_characters_or_more() =>
        Assert.All(BuiltinRules.All.Where(static r => r.FixedPrefix), static r =>
        {
            var clause = Assert.Single(r.Gate!.Clauses);
            Assert.False(clause.Caseless, r.Id);
            Assert.All(clause.Literals, static literal => Assert.True(literal.Length >= 3, literal));
        });

    [Fact]
    public void A_url_with_a_password_and_a_password_assignment_pass_the_fixed_prefix_rules()
    {
        var url = string.Concat("q:", "//a:b", "@c");
        var assignment = string.Concat("pass", "word = \"", "abcdefghij0123456789xy", "\"");

        Assert.Equal(ScrubOutcome.Redacted, Redactor.Default.Scrub(url).Outcome);
        Assert.Equal(ScrubOutcome.Redacted, Redactor.Default.Scrub(assignment).Outcome);
        Assert.Equal(ScrubOutcome.Clean, _fixed.Scrub(url).Outcome);
        Assert.Equal(ScrubOutcome.Clean, _fixed.Scrub(assignment).Outcome);
    }

    [Fact]
    public void A_token_with_a_fixed_prefix_is_still_found_among_byte_noise()
    {
        var token = "ghp_" + new string('a', 36);

        var hit = Assert.Single(_fixed.Scrub($"\0\u0001\u00ff {token}\0").Hits);

        Assert.Equal("github-token", hit.Rule);
    }

    [Fact]
    public void The_fixed_prefix_redactor_is_made_once() => Assert.Same(Redactor.Default.FixedPrefixRules, Redactor.Default.FixedPrefixRules);
}
