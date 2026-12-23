using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Callers;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// A client forgets its credential on 401, so the gate answers 401 only when it read the store and the device is not there. A read that fails is 503
/// SND-REMOTE-009, and remote access turned off under a request is 503 SND-REMOTE-004.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteUnreadableDataTests
{
    private static readonly Error _broken = SindriErrors.InvalidInput.With("the ledger can't be read");

    [Theory]
    [InlineData("find")]
    [InlineData("live")]
    [InlineData("state")]
    public async Task A_read_that_fails_is_503_and_never_401(string read)
    {
        var store = new FakePairedDeviceStore(TimeProvider.System);
        await using var host = new Running(store);
        var credential = await host.Start();
        store.FailsToFind = read == "find" ? _broken : null;
        store.FailsToCheck = read == "live" ? _broken : null;
        store.FailsToReadState = read == "state" ? _broken : null;

        var answer = await host.Ping(credential);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "SND-REMOTE-009"), answer);
    }

    [Fact]
    public async Task Remote_access_turned_off_between_the_gates_two_reads_is_503_and_never_401()
    {
        var store = new FakePairedDeviceStore(TimeProvider.System);
        await using var host = new Running(store);
        var credential = await host.Start();
        store.Found = () => _ = store.SetEnabled(enabled: false, "test", CancellationToken.None).AsTask();

        var answer = await host.Ping(credential);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "SND-REMOTE-004"), answer);
    }

    private sealed class Running(FakePairedDeviceStore store) : IAsyncDisposable
    {
        private readonly RemoteHost _host = new() { Store = store };

        internal async Task<string> Start()
        {
            await _host.InitializeAsync();
            _ = await _host.On();
            var (_, credential) = await _host.Device();
            return credential;
        }

        internal async Task<(HttpStatusCode Status, string? Code)> Ping(string credential)
        {
            var answer = await _host.Remote.Ask(CallerRequests.Get("/sindri/ping", RemoteHost.Bearer(credential)));
            return (answer.Status, answer.Code);
        }

        public ValueTask DisposeAsync() => _host.DisposeAsync();
    }
}
