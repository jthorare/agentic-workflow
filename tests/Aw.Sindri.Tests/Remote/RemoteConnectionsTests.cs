using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Tests.Remote;

/// <summary>The registry a revoke cancels through (R5-03; model specs/tla/RemotePairing): a registered connection is cancelled, an ended one is forgotten.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteConnectionsTests
{
    private static readonly DeviceId _phone = DeviceId.From("dev_" + new string('1', 32));
    private static readonly DeviceId _laptop = DeviceId.From("dev_" + new string('2', 32));

    [Fact]
    public void Cancel_ends_every_connection_of_that_device_and_no_other()
    {
        var connections = new RemoteConnections();
        using var first = connections.Register(_phone);
        using var second = connections.Register(_phone);
        using var other = connections.Register(_laptop);

        var cancelled = connections.Cancel(_phone);

        Assert.Equal(2, cancelled);
        Assert.True(first.Token.IsCancellationRequested && second.Token.IsCancellationRequested);
        Assert.False(other.Token.IsCancellationRequested);
    }

    [Fact]
    public void A_connection_that_ended_is_no_longer_registered()
    {
        var connections = new RemoteConnections();
        var connection = connections.Register(_phone);
        Assert.Equal(1, connections.Count);

        connection.Dispose();

        Assert.Equal(0, connections.Count);
        Assert.Equal(0, connections.Cancel(_phone));
    }

    [Fact]
    public void Cancel_all_ends_every_device()
    {
        var connections = new RemoteConnections();
        using var first = connections.Register(_phone);
        using var second = connections.Register(_laptop);

        Assert.Equal(2, connections.CancelAll());
        Assert.True(first.Token.IsCancellationRequested && second.Token.IsCancellationRequested);
    }

    // why: a revoke or an off must end every connection, also when what one of them runs on cancel throws
    [Fact]
    public void A_callback_that_throws_doesnt_keep_the_other_connections_open()
    {
        var connections = new RemoteConnections();
        using var first = connections.Register(_phone);
        using var second = connections.Register(_phone);
        using var third = connections.Register(_phone);
        using var one = first.Token.Register(static () => throw new InvalidOperationException("a callback"));
        using var two = second.Token.Register(static () => throw new InvalidOperationException("a callback"));
        using var three = third.Token.Register(static () => throw new InvalidOperationException("a callback"));

        _ = connections.Cancel(_phone);

        Assert.True(first.Token.IsCancellationRequested && second.Token.IsCancellationRequested && third.Token.IsCancellationRequested);
    }

    [Fact]
    public void An_on_takes_requests_again_only_when_no_off_is_waiting()
    {
        var connections = new RemoteConnections();
        connections.OffBegins();
        connections.TurnOn();
        Assert.Equal((true, true), (connections.Off, connections.OffPending));

        connections.OffEnds();
        Assert.Equal((true, false), (connections.Off, connections.OffPending));   // off stays off until the next on
        connections.TurnOn();
        Assert.False(connections.Off);
    }

    [Fact]
    public async Task Cancelling_and_ending_at_once_never_throws()
    {
        var connections = new RemoteConnections();

        for (var round = 0; round < 200; round++)
        {
            var connection = connections.Register(_phone);
            var cancel = Task.Run(() => connections.Cancel(_phone), TestContext.Current.CancellationToken);
            connection.Dispose();
            _ = await cancel;
        }

        Assert.Equal(0, connections.Count);
    }

    [Fact]
    public void A_cancel_callback_that_revokes_again_does_not_deadlock()
    {
        var connections = new RemoteConnections();
        using var connection = connections.Register(_phone);
        using var registration = connection.Token.Register(() => _ = connections.Cancel(_phone));

        Assert.Equal(1, connections.Cancel(_phone));
    }
}
