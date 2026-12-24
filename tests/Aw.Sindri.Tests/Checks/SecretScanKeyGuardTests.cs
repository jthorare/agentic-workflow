using Aw.Redaction;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Infrastructure.Text;

namespace Aw.Sindri.Tests.Checks;

/// <summary>#5283's guards: what the staged scan does around a key header today and must still do once it reads a key across lines.</summary>
[Trait("Lane", "unit")]
public sealed class SecretScanKeyGuardTests
{
    private const string Rule = "X-1";

    private static readonly RedactingSecretFinder _finder = new(Redactor.Default);

    [Fact]
    public void Prose_that_only_mentions_a_BEGIN_header_gives_nothing()
    {
        IReadOnlyList<string> texts =
        [
            "A PEM file starts with a header line.",
            MadeUpKey.Begin("RSA") + " is the header line",
            "The lines after it are base64, 64 characters each, and the last line is the footer.",
            "Never commit one: rotate the key when it happens.",
        ];

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("docs/keys.md", 10, texts), _finder);

        Assert.Empty(found);
    }

    [Fact]
    public void A_BEGIN_line_alone_followed_by_prose_gives_nothing()
    {
        IReadOnlyList<string> texts = [MadeUpKey.Begin("RSA"), "(key body removed)", MadeUpKey.End("RSA")[..8]];

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("docs/keys.md", 1, texts), _finder);

        Assert.Empty(found);
    }

    [Fact]
    public void Lines_of_two_files_that_form_a_key_only_when_joined_give_nothing()
    {
        var key = MadeUpKey.FileLines("RSA");
        IReadOnlyList<AddedLine> lines = [.. MadeUpKey.Added("a.txt", 1, ["notes", key[0]]), .. MadeUpKey.Added("b.txt", 3, key.Skip(1))];

        var found = SecretScan.Findings(Rule, lines, _finder);

        Assert.Empty(found);
    }

    [Fact]
    public void Added_lines_that_are_not_consecutive_in_the_file_are_not_joined()
    {
        var key = MadeUpKey.FileLines("RSA");
        IReadOnlyList<AddedLine> lines = [new AddedLine("notes.txt", 1, key[0]), .. MadeUpKey.Added("notes.txt", 10, key.Skip(1))];

        var found = SecretScan.Findings(Rule, lines, _finder);

        Assert.Empty(found);
    }

    [Fact]
    public void A_key_flattened_onto_one_line_is_one_finding_not_two()
    {
        IReadOnlyList<string> texts = ["before", string.Join(' ', MadeUpKey.FileLines("RSA")), "after"];

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("one-line.txt", 5, texts), _finder);

        var finding = Assert.Single(found);
        Assert.Equal(6, finding.Line);
    }

    [Fact]
    public void A_key_on_one_line_followed_by_base64_lines_is_one_finding()
    {
        IReadOnlyList<string> texts = [string.Join(' ', MadeUpKey.FileLines("EC")), MadeUpKey.BodyLine(7), MadeUpKey.BodyLine(8)];

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("one-line.txt", 1, texts), _finder);

        var finding = Assert.Single(found);
        Assert.Equal(1, finding.Line);
    }

    [Fact]
    public void A_header_mentioned_at_the_top_of_a_big_new_file_gives_nothing()
    {
        IReadOnlyList<string> texts = [MadeUpKey.Begin("RSA") + " is the header line", .. Enumerable.Repeat("An ordinary line of a long document that says nothing about keys.", 100_000)];

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("docs/long.md", 1, texts), _finder);

        Assert.Empty(found);   // a scan of the joined text that ran out of time would be a finding
    }
}
