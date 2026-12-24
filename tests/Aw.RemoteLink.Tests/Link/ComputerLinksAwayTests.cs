using Aw.RemoteLink.Core;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>A link made while the app is off the screen is off the screen too.</summary>
[Trait("Lane", "unit")]
public sealed class ComputerLinksAwayTests
{
    [Fact]
    public async Task A_link_made_while_the_app_is_away_starts_off_the_screen()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Rig.Links.Suspend();

        var link = f.Rig.Links.For(f.Link.Computer).Value;
        var state = await link.Connect(LinkFixture.Ct);

        // why: a dial proven off the screen is still to be checked
        Assert.Equal(LinkPhase.CheckingLink, state.Value.Phase);
    }
}
