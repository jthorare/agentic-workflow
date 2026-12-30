namespace Aw.Redaction.Tests;

[Trait("Lane", "unit")]
public sealed class SqlNormalizerTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("SELECT col2 FROM t3 WHERE key = $1 AND qty > @p2 AND x = ?", "SELECT col2 FROM t3 WHERE key = $1 AND qty > @p2 AND x = ?")]
    [InlineData("VALUES ('a''b', 'line\nbreak', '', 'a@example.test')", "VALUES (?, ?, ?, ?)")]
    [InlineData("SELECT 'path\\', 'hidden', E'a\\'b', N'word'", "SELECT ?, ?, ?, ?")]
    [InlineData("VALUES (-1, +2, 0.25, .3, 4., -5e+4, 6.78E-9, 1_234)", "VALUES (?, ?, ?, ?, ?, ?, ?, ?)")]
    [InlineData("SELECT cost-42, 1+2, amount*-3 FROM t", "SELECT cost-?, ?+?, amount*? FROM t")]
    [InlineData("SELECT 0xDEADBEEF, 0X123A, x'CAFE', B'1010'", "SELECT ?, ?, ?, ?")]
    [InlineData("SELECT aa55cc00-a0b1-1234-8acD-bcda00112233, 00112233-4455-6677-8899-aabbccddeeff", "SELECT ?, ?")]
    [InlineData("SELECT aabbccddeeff00112233445566778899, '00112233-4455-6677-8899-aabbccddeeff'", "SELECT ?, ?")]
    [InlineData("SELECT/* name ' */col2 -- note 'value'\n FROM t WHERE x = $$'text'$$ OR y = $body$42$body$", "SELECT col2 FROM t WHERE x = ? OR y = ?")]
    [InlineData("SELECT \"col2\", \"a@example.test\", 'open''end", "SELECT \"col2\", ?, ?")]
    [InlineData("SELECT $tag$unclosed 'hidden'", "SELECT ?")]
    [InlineData("SELECT 4 /* outer /* inside */ private */", "SELECT ?")]
    public void Normalize_keeps_the_statement_without_its_values(string sql, string expected) =>
        Assert.Equal(expected, SqlNormalizer.Normalize(sql).Text);

    [Fact]
    public void Normalize_scrubs_a_secret_used_as_an_identifier() =>
        Assert.Equal("SELECT [REDACTED:aws-access-key] FROM t", SqlNormalizer.Normalize("SELECT " + Shapes.Aws("AKIA") + " FROM t").Text);

    [Theory]
    [InlineData(511, "")]
    [InlineData(510, "\U0001F680")]
    public void Truncation_keeps_only_complete_surrogate_pairs(int length, string suffix)
    {
        var prefix = "SELECT " + new string('a', length - 7);

        Assert.Equal(prefix + suffix, SqlNormalizer.Normalize(prefix + "\U0001F680 FROM t").Text);
    }

    [Fact]
    public void Normalize_limits_the_template_after_removing_literals()
    {
        var sql = "SELECT '" + new string('x', 600) + "', " + new string('a', 600);

        Assert.Equal("SELECT ?, " + new string('a', 502), SqlNormalizer.Normalize(sql).Text);
    }
}
