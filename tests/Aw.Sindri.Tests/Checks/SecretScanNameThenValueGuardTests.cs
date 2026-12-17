using Aw.Redaction;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Infrastructure.Text;

namespace Aw.Sindri.Tests.Checks;

/// <summary>#5375's guards: what the staged scan does today around a line that ends in a secret's name and must still do once it reads the next line with it.</summary>
[Trait("Lane", "unit")]
public sealed class SecretScanNameThenValueGuardTests
{
    private const string Rule = "X-1";
    private const string MadeUp = "a1b2c3d4e5f6a7b8c9d0e1f2";

    private static readonly RedactingSecretFinder _finder = new(Redactor.Default);

    private static readonly string _name = string.Concat("API", "_KEY=");

    [Theory]
    [InlineData("The key comes from the vault, see page 12 of the runbook.")]
    [InlineData("")]
    [InlineData("changeme")]
    [InlineData("your-own-key-value-goes-here")]
    [InlineData("<your-key-of-24-characters>")]
    [InlineData("\"${KEY_FROM_THE_VAULT_V2}\"")]
    [InlineData("[REDACTED:secret-assignment]")]
    public void A_name_followed_by_prose_nothing_or_a_placeholder_gives_nothing(string next)
    {
        var found = SecretScan.Findings(Rule, MadeUpKey.Added("docs/setup.md", 1, [_name, next, "after"]), _finder);

        Assert.Empty(found);
    }

    [Theory]
    [InlineData("OTEL_EXPORTER_OTLP_PORT=4317")]
    [InlineData("GOOGLE_OAUTH2_CLIENT_ID=")]
    [InlineData("upload.max-size-in-bytes-v2 = 1048576")]
    [InlineData("  upload_max_size_in_bytes_v2: 1048576")]
    [InlineData("  upload_max_size_in_bytes_v2:")]
    public void An_empty_name_followed_by_another_setting_gives_nothing(string next)
    {
        var found = SecretScan.Findings(Rule, MadeUpKey.Added(".env.example", 1, [_name, next]), _finder);

        Assert.Empty(found);
    }

    [Fact]
    public void A_value_after_an_empty_line_is_not_joined_to_the_name()
    {
        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.env", 1, [_name, string.Empty, MadeUp]), _finder);

        Assert.Empty(found);
    }

    [Fact]
    public void Added_lines_that_are_not_adjacent_in_the_file_are_not_joined()
    {
        IReadOnlyList<AddedLine> lines = [new AddedLine("a.env", 1, _name), new AddedLine("a.env", 3, MadeUp)];

        Assert.Empty(SecretScan.Findings(Rule, lines, _finder));
    }

    [Fact]
    public void Lines_of_two_files_are_not_joined()
    {
        IReadOnlyList<AddedLine> lines = [new AddedLine("a.env", 1, _name), new AddedLine("b.txt", 2, MadeUp)];

        Assert.Empty(SecretScan.Findings(Rule, lines, _finder));
    }

    [Fact]
    public void A_resource_name_below_a_SECRET_key_gives_nothing()
    {
        var name = string.Concat("ESO_", "SECRET:");

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.yaml", 1, [name, "  demo-background-effect-cluster-v2-env"]), _finder);

        Assert.Empty(found);
    }

    [Fact]
    public void A_line_with_its_own_secret_that_also_ends_in_a_name_is_one_finding()
    {
        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.env", 1, [_name + MadeUp + " " + _name, MadeUp]), _finder);

        var finding = Assert.Single(found);
        Assert.Equal(1, finding.Line);
    }

    [Fact]
    public void A_next_line_with_its_own_secret_is_one_finding_at_that_line()
    {
        var token = string.Concat("g", "hp", "_", new string('a', 18), "1B2c3D4e5F6g7H8i9J");

        var found = SecretScan.Findings(Rule, MadeUpKey.Added("a.env", 1, [_name, token]), _finder);

        var finding = Assert.Single(found);
        Assert.Equal(2, finding.Line);
    }

    [Fact]
    public void Lines_of_a_binary_file_are_not_joined()
    {
        var found = SecretScan.Findings(Rule, [.. MadeUpKey.Added("blob.bin", 1, ["\0\u0001", _name, MadeUp]).Select(static l => l with { InBinaryFile = true })], _finder);

        Assert.Empty(found);
    }
}
