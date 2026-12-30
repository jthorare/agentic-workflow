using Aw.Sindri.Core.Workshop.Otel;

namespace Aw.Sindri.Tests.Workshop.Otel;

public sealed class WorkshopSqlNormalizerTests
{
    [Fact, Trait("Lane", "unit")]
    public void Normalize_replaces_single_quoted_strings_and_numbers_with_placeholders()
    {
        var sql = "SELECT id, name FROM users WHERE email = 'alice@acme.test' AND age >= 42 AND balance < 19.95";

        var normalized = WorkshopSqlNormalizer.Normalize(sql);

        Assert.Equal("SELECT id, name FROM users WHERE email = ? AND age >= ? AND balance < ?", normalized);
        Assert.DoesNotContain("alice@acme.test", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("42", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("19.95", normalized, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Normalize_handles_escaped_quotes_prefixed_strings_and_dollar_quotes()
    {
        var sql = "SELECT * FROM notes WHERE author = 'O''Brien' AND raw = X'deadbeef' AND note = E'don\\'t leak SENTINEL_A' AND body = $$SENTINEL_B$$";

        var normalized = WorkshopSqlNormalizer.Normalize(sql);

        Assert.Equal("SELECT * FROM notes WHERE author = ? AND raw = ? AND note = ? AND body = ?", normalized);
        Assert.DoesNotContain("Brien", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("deadbeef", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("SENTINEL_A", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("SENTINEL_B", normalized, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Normalize_replaces_hex_uuid_and_scientific_literals_while_preserving_identifiers()
    {
        var sql = "SELECT u1.col2, \"user_1\" FROM users_v2 u1 WHERE u1.id = 550e8400-e29b-41d4-a716-446655440000 AND u1.hash = 0x1a2b3c4d AND u1.rate = 1.5e-3 AND u1.tenant = $1";

        var normalized = WorkshopSqlNormalizer.Normalize(sql);

        Assert.Equal("SELECT u1.col2, \"user_1\" FROM users_v2 u1 WHERE u1.id = ? AND u1.hash = ? AND u1.rate = ? AND u1.tenant = $1", normalized);
        Assert.DoesNotContain("550e8400", normalized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("1a2b3c4d", normalized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact, Trait("Lane", "unit")]
    public void Normalize_never_leaks_pii_after_trailing_backslash_or_unclosed_quote()
    {
        var trailingBackslash = "SELECT * FROM files WHERE dir = 'C:\\' AND secret = 'SENTINEL_PII_001'";
        var unclosed = "SELECT * FROM users WHERE ssn = 'SENTINEL_PII_002";

        var cleanBackslash = WorkshopSqlNormalizer.Normalize(trailingBackslash);
        var cleanUnclosed = WorkshopSqlNormalizer.Normalize(unclosed);

        Assert.Equal("SELECT * FROM files WHERE dir = ? AND secret = ?", cleanBackslash);
        Assert.Equal("SELECT * FROM users WHERE ssn = ?", cleanUnclosed);
        Assert.DoesNotContain("SENTINEL_PII_001", cleanBackslash, StringComparison.Ordinal);
        Assert.DoesNotContain("SENTINEL_PII_002", cleanUnclosed, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Normalize_returns_empty_for_null_or_whitespace()
    {
        Assert.Equal(string.Empty, WorkshopSqlNormalizer.Normalize(sql: null));
        Assert.Equal(string.Empty, WorkshopSqlNormalizer.Normalize("   \t\n  "));
    }
}
