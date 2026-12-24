using Aw.Redaction;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Infrastructure.Text;

namespace Aw.Sindri.Tests.Checks;

/// <summary>#5283: a private key in its normal file shape (a BEGIN line, base64 lines, an END line) is one finding at its BEGIN line. No single line of it matches the key rule.</summary>
[Trait("Lane", "unit")]
public sealed class SecretScanMultiLineKeyTests
{
    private const string Rule = "X-1";

    private static readonly RedactingSecretFinder _finder = new(Redactor.Default);

    [Fact]
    public void A_key_file_added_whole_is_one_finding_at_its_BEGIN_line()
    {
        var lines = MadeUpKey.Added("deploy/id_rsa", 1, MadeUpKey.FileLines("RSA"));

        var found = SecretScan.Findings(Rule, lines, _finder);

        var finding = Assert.Single(found);
        Assert.Equal("deploy/id_rsa", finding.Path);
        Assert.Equal(1, finding.Line);
        Assert.Equal(Rule, finding.Rule);
    }

    [Fact]
    public void A_key_after_other_added_lines_is_one_finding_at_its_BEGIN_line()
    {
        IReadOnlyList<string> texts = ["# deploy notes", "The key below is for the staging box.", string.Empty, .. MadeUpKey.FileLines("RSA"), "end of notes"];
        var lines = MadeUpKey.Added("docs/deploy.md", 40, texts);

        var found = SecretScan.Findings(Rule, lines, _finder);

        var finding = Assert.Single(found);
        Assert.Equal("docs/deploy.md", finding.Path);
        Assert.Equal(43, finding.Line);
    }

    [Theory]
    [InlineData("")]
    [InlineData("RSA")]
    [InlineData("EC")]
    [InlineData("DSA")]
    [InlineData("OPENSSH")]
    [InlineData("ENCRYPTED")]
    public void A_key_under_any_header_label_is_one_finding_at_its_BEGIN_line(string label)
    {
        var lines = MadeUpKey.Added("keys/a.pem", 1, MadeUpKey.FileLines(label));

        var found = SecretScan.Findings(Rule, lines, _finder);

        var finding = Assert.Single(found);
        Assert.Equal(1, finding.Line);
    }

    [Fact]
    public void A_key_with_no_END_line_is_one_finding_at_its_BEGIN_line()
    {
        var lines = MadeUpKey.Added("keys/cut.pem", 7, MadeUpKey.FileLines("EC", bodyLines: 2, terminated: false));

        var found = SecretScan.Findings(Rule, lines, _finder);

        var finding = Assert.Single(found);
        Assert.Equal(7, finding.Line);
    }

    [Fact]
    public void Two_keys_in_one_file_are_one_finding_each()
    {
        IReadOnlyList<string> texts = [.. MadeUpKey.FileLines("RSA"), .. MadeUpKey.FileLines("EC")];
        var lines = MadeUpKey.Added("keys/both.pem", 1, texts);

        var found = SecretScan.Findings(Rule, lines, _finder);

        Assert.Equal([("keys/both.pem", 1), ("keys/both.pem", 6)], found.Select(static f => (f.Path, f.Line)));
    }

    [Fact]
    public void A_key_in_each_of_two_files_is_one_finding_per_file()
    {
        IReadOnlyList<AddedLine> lines = [.. MadeUpKey.Added("a.pem", 1, MadeUpKey.FileLines("RSA")), .. MadeUpKey.Added("b.pem", 1, MadeUpKey.FileLines("OPENSSH"))];

        var found = SecretScan.Findings(Rule, lines, _finder);

        Assert.Equal([("a.pem", 1), ("b.pem", 1)], found.Select(static f => (f.Path, f.Line)));
    }

    [Fact]
    public void The_finding_for_a_multi_line_key_holds_no_key_text()
    {
        var lines = MadeUpKey.Added("deploy/id_rsa", 1, MadeUpKey.FileLines("RSA"));

        var found = SecretScan.Findings(Rule, lines, _finder);

        var finding = Assert.Single(found);
        Assert.DoesNotContain(MadeUpKey.BodyLine(0)[..16], finding.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("-----", finding.Message, StringComparison.Ordinal);
    }
}
