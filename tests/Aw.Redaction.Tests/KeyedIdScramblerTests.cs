namespace Aw.Redaction.Tests;

[Trait("Lane", "unit")]
public sealed class KeyedIdScramblerTests
{
    [Fact]
    public void Scramble_uses_the_first_eight_bytes_of_HMAC_SHA256_and_copies_the_key()
    {
        var key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        var scrambler = new KeyedIdScrambler(key);
        Array.Clear(key);

        Assert.Equal("s:9f5d51435292577b", scrambler.Scramble("row-π", "s").Text);
    }

    [Fact]
    public void Same_id_links_only_within_one_machine_and_prefix()
    {
        var first = new KeyedIdScrambler("synthetic-key-one"u8.ToArray());
        var same = new KeyedIdScrambler("synthetic-key-one"u8.ToArray());
        var other = new KeyedIdScrambler("synthetic-key-two"u8.ToArray());
        var token = first.Scramble("row-1");

        Assert.Equal(token, same.Scramble("row-1"));
        Assert.NotEqual(token, other.Scramble("row-1"));
        Assert.NotEqual(token, first.Scramble("row-2"));
        Assert.NotEqual(token.Text[2..], first.Scramble("row-1", "v").Text[2..], StringComparer.Ordinal);
        Assert.Equal(token, first.Scramble("row-1", "private"));
        Assert.Matches("^f:[0-9a-f]{16}$", token.Text);
    }

    [Fact]
    public void Rejects_a_nonzero_key_shorter_than_sixteen_bytes() =>
        Assert.Throws<ArgumentException>("secret", () => new KeyedIdScrambler("123456789012345"u8.ToArray()));

    [Theory]
    [InlineData(16)]
    [InlineData(32)]
    public void Rejects_an_all_zero_key_even_at_valid_lengths(int length) =>
        Assert.Throws<ArgumentException>("secret", () => new KeyedIdScrambler(new byte[length]));

    [Fact]
    public void Accepts_a_nonzero_sixteen_byte_key()
    {
        var scrambler = new KeyedIdScrambler("1234567890123456"u8.ToArray());

        Assert.StartsWith("f:", scrambler.Scramble("row-1").Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_key_is_rejected() => Assert.Throws<ArgumentException>(() => new KeyedIdScrambler([]));
}
