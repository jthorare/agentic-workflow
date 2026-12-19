using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>Socket tickets (issue 5561): one use, one path, one device, 30 seconds.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteTicketsTests
{
    private const string Path = "/sindri/sessions/claude-code/abc/terminal";
    private static readonly DeviceId _phone = DeviceId.From("dev_" + new string('1', 32));

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public RemoteTicketsTests()
    {
        Tickets = new RemoteTickets(new SequentialRemoteEntropy(), _clock);
    }

    private RemoteTickets Tickets { get; }

    [Fact]
    public void A_ticket_names_its_device_once()
    {
        var (ticket, expires) = Tickets.Issue(_phone, Path);

        var first = Tickets.Redeem(ticket, Path);
        var second = Tickets.Redeem(ticket, Path);

        Assert.Equal(_phone, first);
        Assert.Null(second);
        Assert.Equal(KnownInstants.Epoch + TimeSpan.FromSeconds(30), expires);
        Assert.Equal(43, ticket.Length);
    }

    [Fact]
    public void A_ticket_for_another_path_is_used_up_and_opens_nothing()
    {
        var (ticket, _) = Tickets.Issue(_phone, Path);

        var other = Tickets.Redeem(ticket, "/sindri/test/echo");
        var right = Tickets.Redeem(ticket, Path);

        Assert.Null(other);
        Assert.Null(right);   // why: a ticket seen on a wrong path may have leaked, so it is gone
    }

    [Fact]
    public void A_ticket_stops_working_after_30_seconds()
    {
        var (early, _) = Tickets.Issue(_phone, Path);
        var (late, _) = Tickets.Issue(_phone, Path);
        _clock.Advance(TimeSpan.FromSeconds(29));
        var inTime = Tickets.Redeem(early, Path);
        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(_phone, inTime);
        Assert.Null(Tickets.Redeem(late, Path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-ticket")]
    public void An_unknown_ticket_opens_nothing(string ticket) => Assert.Null(Tickets.Redeem(ticket, Path));

    [Fact]
    public void Two_tickets_differ_and_each_names_its_own_device()
    {
        var laptop = DeviceId.From("dev_" + new string('2', 32));
        var (first, _) = Tickets.Issue(_phone, Path);
        var (second, _) = Tickets.Issue(laptop, Path);

        Assert.NotEqual(first, second, StringComparer.Ordinal);
        Assert.Equal(laptop, Tickets.Redeem(second, Path));
        Assert.Equal(_phone, Tickets.Redeem(first, Path));
    }
}
