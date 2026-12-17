using Aw.Redaction;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Infrastructure.Text;

namespace Aw.Sindri.Tests.Checks;

/// <summary>#5375: a secret whose value is on the added line after its name is one finding, at the line of the name. Neither line matches a rule by itself. The names are built from parts, so no line here holds one.</summary>
[Trait("Lane", "unit")]
public sealed class SecretScanNameThenValueTests
{
    private const string Rule = "X-1";
    private const string MadeUp = "a1b2c3d4e5f6a7b8c9d0e1f2";

    private static readonly RedactingSecretFinder _finder = new(Redactor.Default);

    private static readonly string _name = string.Concat("API", "_KEY=");

    [Fact]
    public void A_quoted_value_on_the_line_after_its_name_is_one_finding_at_the_name()
    {
        var name = string.Concat("\"api", "_key\":");

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("config/app.json", 1, [name, $"    \"{MadeUp}\""]), _finder);

        var finding = Assert.Single(found);
        Assert.Equal("config/app.json", finding.Path);
        Assert.Equal(1, finding.Line);
        Assert.Equal(Rule, finding.Rule);
    }

    [Theory]
    [InlineData("const githubTo", "ken =", "  \"" + MadeUp + "\";")]
    [InlineData("'pass", "word' : ", "'" + MadeUp + "'")]
    [InlineData("API", "_KEY=", MadeUp)]
    [InlineData("API", "_KEY = \t", MadeUp)]
    [InlineData("API", "_KEY=\r", MadeUp + "\r")]
    [InlineData("  DB_PASS", "WORD:", "    " + MadeUp)]
    [InlineData("X-Api", "-Key:", "  " + MadeUp)]
    [InlineData("API", "_KEY:", MadeUp + "=")]
    [InlineData("API", "_KEY:", MadeUp + "== # made up")]
    public void A_name_in_any_style_that_may_break_the_line_is_one_finding_at_the_name(string nameStart, string nameEnd, string value)
    {
        IReadOnlyList<string> texts = ["before", nameStart + nameEnd, value, "after"];

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.txt", 40, texts), _finder);

        var finding = Assert.Single(found);
        Assert.Equal(41, finding.Line);
    }

    [Fact]
    public void Two_names_with_their_values_below_are_one_finding_each()
    {
        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.env", 1, [_name, MadeUp, _name, MadeUp]), _finder);

        Assert.Equal([("a.env", 1), ("a.env", 3)], found.Select(static f => (f.Path, f.Line)));
    }

    [Fact]
    public void A_name_shaped_value_below_a_key_that_holds_the_credential_is_one_finding()
    {
        var name = string.Concat("JWT", "_SECRET:");

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.yaml", 1, [name, "  demo-background-effect-cluster-v2-env"]), _finder);

        var finding = Assert.Single(found);
        Assert.Equal(1, finding.Line);
    }

    [Fact]
    public void The_finding_holds_no_part_of_the_value()
    {
        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.env", 1, [_name, MadeUp]), _finder);

        var finding = Assert.Single(found);
        Assert.DoesNotContain(MadeUp[..8], finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_joined_text_whose_scan_could_not_finish_is_a_finding_at_the_name()
    {
        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.env", 4, ["before", _name, "after"]), new JoinedTextFinder { CompletesJoined = false });

        var finding = Assert.Single(found);
        Assert.Equal(5, finding.Line);
    }

    [Theory]
    [InlineData("secret-assignment", 1)]
    [InlineData("bearer", 0)]
    public void Only_the_secret_assignment_rule_counts_in_the_joined_text(string hitRule, int findings)
    {
        var finder = new JoinedTextFinder { JoinedHits = [new SecretHit(hitRule, string.Empty, "made-up")] };

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.env", 1, [_name, "after"]), finder);

        Assert.Equal(findings, found.Count);
    }

    // Finds nothing in a single line and answers as told for a joined text (the only one with a line break).
    private sealed class JoinedTextFinder : ISecretFinder
    {
        internal bool CompletesJoined { get; init; } = true;

        internal IReadOnlyList<SecretHit> JoinedHits { get; init; } = [];

        public IReadOnlyList<SecretHit> Find(string text, out bool complete)
        {
            var joined = text.Contains('\n', StringComparison.Ordinal);
            complete = !joined || CompletesJoined;
            return joined ? JoinedHits : [];
        }

        public IReadOnlyList<SecretHit> FindFixedPrefix(string text, out bool complete) => Find(text, out complete);
    }
}
