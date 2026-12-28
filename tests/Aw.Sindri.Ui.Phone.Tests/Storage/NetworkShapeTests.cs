using System.Net;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Storage;

/// <summary>Which path updates of the phone count as another network: a change of the interfaces in use, of the places on them or of the gateways.</summary>
[Trait("Lane", "unit")]
public sealed class NetworkShapeTests
{
    private readonly NetworkShape _shape = new();

    [Fact]
    public void The_first_network_and_an_update_that_keeps_the_interfaces_are_no_change()
    {
        Assert.False(Told(["en0/Wifi", "pdp_ip0/Cellular"]));
        Assert.False(Told(["en0/Wifi", "pdp_ip0/Cellular"]));
    }

    [Theory]
    [InlineData("pdp_ip0/Cellular")]
    [InlineData("en0/Wired")]
    [InlineData("en0/Wifi", "utun3/Other")]
    public void Other_names_or_types_are_another_network(params string[] now)
    {
        _ = Told(["en0/Wifi"]);

        Assert.True(Told(now));
    }

    [Fact]
    public void A_network_that_comes_back_after_none_is_a_change_and_the_loss_is_not()
    {
        _ = Told(["en0/Wifi"]);

        Assert.False(Told([], usable: false));
        Assert.True(Told(["en0/Wifi"]));
    }

    [Fact]
    public void It_has_a_network_until_an_update_says_nothing_is_usable()
    {
        Assert.True(_shape.HasNetwork);
        _ = Told([], usable: false);
        Assert.False(_shape.HasNetwork);
        _ = Told(["en0/Wifi"]);
        Assert.True(_shape.HasNetwork);
    }

    [Theory]
    [InlineData("192.0.2.40", "198.51.100.1")]
    [InlineData("192.0.2.17", "192.0.2.254")]
    [InlineData("2001:db8:2::a1", "192.0.2.1")]
    public void Another_address_or_gateway_under_the_same_interface_is_another_network(string address, string gateway)
    {
        _ = OnWifi(["192.0.2.17"], "192.0.2.1");

        Assert.True(OnWifi([address], gateway));
    }

    [Fact]
    public void The_same_private_address_behind_another_router_is_another_network()
    {
        _ = OnWifi(["192.0.2.17"], "192.0.2.1", "fe80::1%en0");

        Assert.True(OnWifi(["192.0.2.17"], "192.0.2.1", "fe80::2%en0"));
    }

    [Fact]
    public void Another_IPv6_prefix_is_another_network()
    {
        _ = OnWifi(["2001:db8:1::a1"], "fe80::1%en0");

        Assert.True(OnWifi(["2001:db8:2::a1"], "fe80::1%en0"));
    }

    [Fact]
    public void A_new_temporary_IPv6_address_in_the_same_prefix_is_no_change()
    {
        _ = OnWifi(["192.0.2.17", "2001:db8:1::a1", "2001:db8:1::b2"], "192.0.2.1");

        Assert.False(OnWifi(["192.0.2.17", "2001:db8:1::a1", "2001:db8:1::c3"], "192.0.2.1"));
        Assert.False(OnWifi(["192.0.2.17", "2001:db8:1::c3"], "192.0.2.1"));
    }

    [Fact]
    public void The_order_of_addresses_and_gateways_and_a_link_local_address_change_nothing()
    {
        _ = OnWifi(["192.0.2.17", "2001:db8:1::a1"], "192.0.2.1", "fe80::1%en0");

        Assert.False(OnWifi(["fe80::77", "2001:db8:1::a1", "192.0.2.17"], "fe80::1%en0", "192.0.2.1"));
    }

    [Fact]
    public void Addresses_that_could_not_be_read_keep_the_last_ones()
    {
        _ = OnWifi(["192.0.2.17"], "192.0.2.1");

        Assert.False(Unread("192.0.2.1"));
        Assert.False(OnWifi(["192.0.2.17"], "192.0.2.1"));
        Assert.False(Unread("192.0.2.1"));
        Assert.True(OnWifi(["192.0.2.40"], "192.0.2.1"));
    }

    [Fact]
    public void A_switch_with_addresses_that_could_not_be_read_is_told_once()
    {
        _ = OnWifi(["192.0.2.17"], "192.0.2.1");

        Assert.True(Unread("192.0.2.254"));
        Assert.False(OnWifi(["192.0.2.40"], "192.0.2.254"));
    }

    [Fact]
    public void An_address_or_gateway_that_is_only_added_is_no_change_and_one_that_goes_is()
    {
        _ = OnWifi(["192.0.2.17"], "192.0.2.1");

        Assert.False(OnWifi(["192.0.2.17", "2001:db8:1::a1"], "192.0.2.1", "fe80::1%en0"));
        Assert.True(OnWifi(["192.0.2.17"], "192.0.2.1", "fe80::1%en0"));
    }

    [Fact]
    public void A_self_assigned_IPv4_address_that_goes_is_no_change()
    {
        _ = OnWifi(["192.0.2.17", "169.254.3.4"], "192.0.2.1");

        Assert.False(OnWifi(["192.0.2.17"], "192.0.2.1"));
    }

    [Theory]
    [InlineData("en0", "en0/Wifi", "pdp_ip0/Cellular")]
    [InlineData("utun3 en0", "utun3/Other", "en0/Wifi", "pdp_ip0/Cellular")]
    [InlineData("utun3", "utun3/Other")]
    [InlineData("")]
    public void The_interface_in_use_is_the_first_and_what_a_tunnel_runs_over(string expected, params string[] interfaces) =>
        Assert.Equal(expected, string.Join(' ', NetworkShape.InUse(interfaces)));

    private bool Unread(params string[] gateways) => _shape.Changed(usable: true, ["en0/Wifi"], addresses: null, gateways);

    private bool Told(IReadOnlyList<string> interfaces, bool usable = true) => _shape.Changed(usable, interfaces, [], []);

    private bool OnWifi(string[] addresses, params string[] gateways) =>
        _shape.Changed(usable: true, ["en0/Wifi"], [.. addresses.Select(IPAddress.Parse)], gateways);
}
