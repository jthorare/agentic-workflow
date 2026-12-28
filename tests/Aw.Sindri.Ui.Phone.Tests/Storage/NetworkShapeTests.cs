using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Storage;

/// <summary>Which path updates of the phone count as another network: a change of the interfaces in use, and nothing else.</summary>
[Trait("Lane", "unit")]
public sealed class NetworkShapeTests
{
    private readonly NetworkShape _shape = new();

    [Fact]
    public void The_first_network_and_an_update_that_keeps_the_interfaces_are_no_change()
    {
        Assert.False(_shape.Changed(usable: true, ["en0/Wifi", "pdp_ip0/Cellular"]));
        Assert.False(_shape.Changed(usable: true, ["en0/Wifi", "pdp_ip0/Cellular"]));
    }

    [Theory]
    [InlineData("pdp_ip0/Cellular")]
    [InlineData("en0/Wired")]
    [InlineData("en0/Wifi", "utun3/Other")]
    public void Other_names_or_types_are_another_network(params string[] now)
    {
        _ = _shape.Changed(usable: true, ["en0/Wifi"]);

        Assert.True(_shape.Changed(usable: true, now));
    }

    [Fact]
    public void A_network_that_comes_back_after_none_is_a_change_and_the_loss_is_not()
    {
        _ = _shape.Changed(usable: true, ["en0/Wifi"]);

        Assert.False(_shape.Changed(usable: false, []));
        Assert.True(_shape.Changed(usable: true, ["en0/Wifi"]));
    }

    [Fact]
    public void It_has_a_network_until_an_update_says_nothing_is_usable()
    {
        Assert.True(_shape.HasNetwork);
        _ = _shape.Changed(usable: false, []);
        Assert.False(_shape.HasNetwork);
        _ = _shape.Changed(usable: true, ["en0/Wifi"]);
        Assert.True(_shape.HasNetwork);
    }
}
