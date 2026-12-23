using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>The pair code and the device credential: their size, their shape, how a typed code is read and what is stored of them.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteSecretsTests
{
    [Fact]
    public void A_code_is_26_base32_characters_in_five_groups_and_reads_back_as_typed()
    {
        var code = RemoteSecrets.NewCode(new SequentialRemoteEntropy());

        var groups = code.Split('-');
        Assert.Equal([5, 5, 5, 5, 6], groups.Select(static g => g.Length));
        Assert.Matches("^[0-9A-HJKMNP-TV-Z-]+$", code);
        Assert.Equal(code.Replace("-", string.Empty, StringComparison.Ordinal), RemoteSecrets.NormalizeCode(code));
    }

    [Fact]
    public void A_code_carries_all_128_bits_of_the_entropy()
    {
        var all = RemoteSecrets.NewCode(new Fixed(0xFF));
        var none = RemoteSecrets.NewCode(new Fixed(0x00));

        Assert.Equal("ZZZZZ-ZZZZZ-ZZZZZ-ZZZZZ-ZZZZZW", all);   // 25 full characters and 3 bits: 11100 is W
        Assert.Equal("00000-00000-00000-00000-000000", none);
    }

    [Fact]
    public void Two_codes_and_two_credentials_differ()
    {
        var entropy = new SequentialRemoteEntropy();

        Assert.NotEqual(RemoteSecrets.NewCode(entropy), RemoteSecrets.NewCode(entropy), StringComparer.Ordinal);
        Assert.NotEqual(RemoteSecrets.NewToken(entropy), RemoteSecrets.NewToken(entropy), StringComparer.Ordinal);
    }

    [Fact]
    public void A_credential_is_256_bits_as_43_url_safe_characters()
    {
        var made = RemoteSecrets.NewToken(new SequentialRemoteEntropy());

        Assert.Equal(43, made.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", made);
    }

    [Theory]
    [InlineData("abcde-fghjk-mnpqr-stvwx-yz0123", "ABCDEFGHJKMNPQRSTVWXYZ0123")]
    [InlineData(" ABCDE FGHJK MNPQR STVWX YZ0123 ", "ABCDEFGHJKMNPQRSTVWXYZ0123")]
    [InlineData("OIL1O-ILOIL-OILOI-LOILO-ILOIL0", "01110110110110110110110110")]
    public void A_typed_code_ignores_case_spaces_and_dashes_and_reads_the_look_alikes(string typed, string expected) =>
        Assert.Equal(expected, RemoteSecrets.NormalizeCode(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ABCDE")]
    [InlineData("ABCDE-FGHJK-MNPQR-STVWX-YZ01234")]
    [InlineData("ABCDE-FGHJK-MNPQR-STVWX-YZ012U")]
    [InlineData("ABCDE-FGHJK-MNPQR-STVWX-YZ012!")]
    public void A_text_that_cannot_be_a_code_is_not_one(string? typed) => Assert.Null(RemoteSecrets.NormalizeCode(typed));

    [Fact]
    public void What_is_stored_is_the_lower_hex_sha256() =>
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", RemoteSecrets.Hash("abc"));

    [Fact]
    public void A_code_lives_five_minutes_a_ticket_30_seconds_and_an_unused_device_30_days() =>
        Assert.Equal((TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(30), TimeSpan.FromDays(30)), (RemoteSecrets.CodeLife, RemoteSecrets.TicketLife, RemoteSecrets.DeviceIdle));

    private sealed class Fixed(byte value) : IRemoteEntropy
    {
        public byte[] Bytes(int count)
        {
            var bytes = new byte[count];
            Array.Fill(bytes, value);
            return bytes;
        }
    }
}
