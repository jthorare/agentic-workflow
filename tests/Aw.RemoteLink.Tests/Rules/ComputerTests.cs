using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;

namespace Aw.RemoteLink.Tests.Rules;

public sealed class ComputerTests
{
    [Fact, Trait("Lane", "unit")]
    public void A_computer_with_a_host_a_user_and_the_default_port_passes() => Assert.True(A.Computer().Build().Check().IsSuccess);

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("-oProxyCommand=x")]
    [InlineData("lap top")]
    [InlineData("lap\ttop")]
    [InlineData("laptop\u0007")]
    public void A_host_that_is_empty_has_a_space_a_control_character_or_a_leading_dash_is_refused(string host) =>
        Assert.True(A.Computer().WithHost(host).Build().Check().IsError);

    [Fact, Trait("Lane", "unit")]
    public void A_host_of_253_characters_passes_and_one_of_254_is_refused()
    {
        Assert.True(A.Computer().WithHost(new string('a', 253)).Build().Check().IsSuccess);
        Assert.True(A.Computer().WithHost(new string('a', 254)).Build().Check().IsError);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("-l")]
    [InlineData("joi smith")]
    [InlineData("joi\n")]
    public void A_user_that_is_empty_has_a_space_a_control_character_or_a_leading_dash_is_refused(string user) =>
        Assert.True(A.Computer().WithUser(user).Build().Check().IsError);

    [Theory, Trait("Lane", "unit")]
    [InlineData(0)]
    [InlineData(65536)]
    [InlineData(-1)]
    public void A_port_outside_1_to_65535_is_refused(int port) => Assert.True(A.Computer().WithPort(port).Build().Check().IsError);

    [Fact, Trait("Lane", "unit")]
    public void The_port_is_22_when_the_person_types_none() =>
        Assert.Equal(22, new Computer(ComputerId.Create("a").Value, "A", "host", "joi").Port);

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("quote'")]
    [InlineData("semi;colon")]
    public void A_computer_id_with_anything_but_letters_digits_and_hyphens_is_refused(string id) => Assert.True(ComputerId.Create(id).IsError);

    [Fact, Trait("Lane", "unit")]
    public void An_install_id_is_32_hex_characters_in_lower_case()
    {
        Assert.Equal("abcdefabcdefabcdefabcdefabcdefab", InstallId.Create("ABCDEFABCDEFABCDEFABCDEFABCDEFAB").Value.Value);
        Assert.True(InstallId.Create("abc").IsError);
        Assert.True(InstallId.Create(new string('g', 32)).IsError);
        Assert.True(InstallId.Create(text: null).IsError);
    }
}
