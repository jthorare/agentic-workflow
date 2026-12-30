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

    [Fact, Trait("Lane", "unit")]
    public void Normalize_strips_line_block_nested_and_unclosed_sql_comments_without_leaking_pii()
    {
        var lineComment = "-- requested by alice@secret.test\nSELECT * FROM users WHERE id = 7";
        var blockComment = "SELECT * FROM users /* user: alice@secret.test */ WHERE id = 7";
        var nestedComment = "SELECT * FROM users /* outer /* inner: alice@secret.test */ tail */ WHERE id = 7";
        var unclosedComment = "SELECT * FROM users WHERE id = 7 /* unclosed alice@secret.test";

        var cleanLine = WorkshopSqlNormalizer.Normalize(lineComment);
        var cleanBlock = WorkshopSqlNormalizer.Normalize(blockComment);
        var cleanNested = WorkshopSqlNormalizer.Normalize(nestedComment);
        var cleanUnclosed = WorkshopSqlNormalizer.Normalize(unclosedComment);

        Assert.Equal("SELECT * FROM users WHERE id = ?", cleanLine);
        Assert.Equal("SELECT * FROM users WHERE id = ?", cleanBlock);
        Assert.Equal("SELECT * FROM users WHERE id = ?", cleanNested);
        Assert.Equal("SELECT * FROM users WHERE id = ?", cleanUnclosed);
        Assert.DoesNotContain("alice@secret.test", cleanLine + cleanBlock + cleanNested + cleanUnclosed, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Normalize_handles_apostrophes_in_comments_without_inverting_quote_parity()
    {
        var lineApostrophe = "-- user's query\nSELECT * FROM users WHERE email = 'alice@secret.test'";
        var blockApostrophe = "SELECT * FROM users /* don't cache */ WHERE email = 'alice@secret.test'";

        var cleanLine = WorkshopSqlNormalizer.Normalize(lineApostrophe);
        var cleanBlock = WorkshopSqlNormalizer.Normalize(blockApostrophe);

        Assert.Equal("SELECT * FROM users WHERE email = ?", cleanLine);
        Assert.Equal("SELECT * FROM users WHERE email = ?", cleanBlock);
        Assert.DoesNotContain("alice@secret.test", cleanLine, StringComparison.Ordinal);
        Assert.DoesNotContain("alice@secret.test", cleanBlock, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Normalize_preserves_dollar_identifiers_while_scrubbing_dollar_quoted_strings()
    {
        var sql = "SELECT a$b$c FROM items WHERE body = $$SENTINEL_DOLLAR$$";

        var normalized = WorkshopSqlNormalizer.Normalize(sql);

        Assert.Equal("SELECT a$b$c FROM items WHERE body = ?", normalized);
        Assert.DoesNotContain("SENTINEL_DOLLAR", normalized, StringComparison.Ordinal);
    }
}
