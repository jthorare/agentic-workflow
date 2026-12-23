using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Words;

[Trait("Lane", "unit")]
public sealed class HostTextTests
{
    [Theory]
    [InlineData("joi@studio-mac.local", "studio-mac.local", "joi", null)]
    [InlineData("  joi@studio-mac.local ", "studio-mac.local", "joi", null)]
    [InlineData("joi@studio-mac.local:2222", "studio-mac.local", "joi", 2222)]
    [InlineData("ssh joi@studio-mac.local -p 2222", "studio-mac.local", "joi", 2222)]
    [InlineData("ssh -p 2222 joi@studio-mac.local", "studio-mac.local", "joi", 2222)]
    [InlineData("ssh -p2222 -l joi studio-mac.local", "studio-mac.local", "joi", 2222)]
    [InlineData("ssh studio-mac.local", "studio-mac.local", null, null)]
    [InlineData("ssh://joi@studio-mac.local:2222", "studio-mac.local", "joi", 2222)]
    [InlineData("SSH://joi@studio-mac.local/", "studio-mac.local", "joi", null)]
    [InlineData("ssh://joi@[fe80::1]:2222", "fe80::1", "joi", 2222)]
    public void A_pasted_address_gives_its_parts(string text, string host, string? user, int? port) =>
        Assert.Equal(new HostParts(host, user, port), HostText.Read(text));

    [Theory]
    [InlineData("")]
    [InlineData("studio-mac.local")]
    [InlineData("10.0.0.12")]
    [InlineData("fe80::1")]
    [InlineData("ssh")]
    [InlineData("joi@")]
    [InlineData("@studio-mac.local")]
    [InlineData("ssh -i key joi@studio-mac.local")]
    [InlineData("ssh joi@studio-mac.local -p 99999")]
    [InlineData("ssh joi@studio-mac.local uptime")]
    [InlineData("ssh joi@-oProxyCommand=x")]
    [InlineData("ssh://joi:@studio-mac.local")]
    [InlineData("https://studio-mac.local")]
    public void Anything_else_stays_as_typed(string text) => Assert.Null(HostText.Read(text));

    [Fact]
    public void An_address_with_a_password_in_it_is_not_taken_apart() => Assert.Null(HostText.Read(string.Concat("ssh://joi:", "typed", "@studio-mac.local")));
}
