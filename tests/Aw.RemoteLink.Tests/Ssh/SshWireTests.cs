using Aw.RemoteLink.Infrastructure.Ssh;

namespace Aw.RemoteLink.Tests.Ssh;

public sealed class SshWireTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("0001", "0000000101")]
    [InlineData("80", "000000020080")]
    [InlineData("0000", "00000000")]
    [InlineData("7F00", "000000027F00")]
    public void A_number_has_no_leading_zeros_and_never_reads_as_negative(string digits, string wire) =>
        Assert.Equal(wire, Convert.ToHexString(SshWire.Number(Convert.FromHexString(digits))));

    [Fact, Trait("Lane", "unit")]
    public void An_ecdsa_signature_becomes_the_numbers_r_and_s() =>
        Assert.Equal(
            "00000013" + Convert.ToHexString("ecdsa-sha2-nistp256"u8) + "0000000B" + "0000000101" + "000000020090",
            Convert.ToHexString(SshWire.Signature("ecdsa-sha2-nistp256", [0x00, 0x01, 0x00, 0x90])));

    [Fact, Trait("Lane", "unit")]
    public void An_ed25519_signature_goes_out_as_it_is() =>
        Assert.Equal("0000000B" + Convert.ToHexString("ssh-ed25519"u8) + "00000002" + "0001", Convert.ToHexString(SshWire.Signature("ssh-ed25519", [0x00, 0x01])));
}
