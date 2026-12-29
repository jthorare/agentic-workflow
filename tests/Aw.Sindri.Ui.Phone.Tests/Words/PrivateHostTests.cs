using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Words;

[Trait("Lane", "unit")]
public sealed class PrivateHostTests
{
    [Theory]
    [InlineData("studio-mac.local", true)]
    [InlineData("STUDIO.LOCAL", true)]
    [InlineData("studio.local.", true)]
    [InlineData("Studio.Local.", true)]
    [InlineData("10.0.0.12", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.255", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.1.2", true)]
    [InlineData("169.254.3.4", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fd12::1", true)]
    [InlineData("::ffff:10.0.0.1", true)]
    [InlineData("2001:db8::1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("mac.example.com", false)]
    [InlineData("mac.example.com.", false)]
    [InlineData("local", false)]
    // why: a one-word name may belong to a private network such as Tailscale, or to ssh's search list, and answer away from home
    [InlineData("studio", false)]
    [InlineData("studio.", false)]
    public void Hosts_that_only_answer_at_home_are_told_apart(string host, bool isPrivate) => Assert.Equal(isPrivate, PrivateHost.Is(host));
}
