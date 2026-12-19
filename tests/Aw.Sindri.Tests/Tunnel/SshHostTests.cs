using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>The one gate every ssh host name passes before it reaches an ssh argument list (tunnel design 1).</summary>
public sealed class SshHostTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("box")]
    [InlineData("joi@box.example")]
    [InlineData("my_host-1.lan")]
    public void Parse_accepts_an_alias_a_host_name_and_user_at_host(string text)
    {
        var host = SshHost.Parse(text);

        Assert.True(host.IsSuccess);
        Assert.Equal(text, host.Value.Value);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("-oProxyCommand=x")]
    [InlineData("-box")]
    [InlineData(".box")]
    [InlineData("@box")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a b")]
    [InlineData("box;ls")]
    [InlineData("$(x)")]
    [InlineData("a/b")]
    [InlineData("box:2222")]
    public void Parse_refuses_a_name_ssh_could_read_as_an_option_or_a_shell_word(string text)
    {
        var host = SshHost.Parse(text);

        Assert.True(host.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, host.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Parse_refuses_null()
    {
        Assert.Equal(SindriErrors.InvalidInput.Code, SshHost.Parse(null).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Parse_accepts_253_characters_and_refuses_254()
    {
        Assert.True(SshHost.Parse(new string('a', 253)).IsSuccess);

        var refused = SshHost.Parse(new string('a', 254));

        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, refused.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Parse_trims_the_whitespace_around_the_name()
    {
        Assert.Equal("box", SshHost.Parse("  box\t").Value.Value);
    }
}
