using System.Globalization;
using Aw.Kernel.Events;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Tests.ContextCalls;

namespace Aw.Sindri.Tests.Sandbox.Learn;

/// <summary>Every ledger row of one type: the read costs the rows of that type, not the length of the log.</summary>
[Lane(TestLane.Unit)]
public sealed class LedgerRowsTests
{
    private static LedgerEvent Event(int sequence, string type) =>
        new(sequence, Epoch: 1, new EventEnvelope<string>(
            new Guid(sequence, 0, 0, new byte[8]), type, SchemaVersion: 1, KnownInstants.Epoch, Actor: "service:test", Tenant: "t", Ring: 0, new Guid(sequence, 1, 0, new byte[8]), CausationId: null, TraceId: null, Payload: "{}"),
            string.Create(CultureInfo.InvariantCulture, $"k{sequence}"), Item: null);

    [Fact]
    public async Task Two_rows_far_apart_in_a_long_log_cost_two_reads()
    {
        var ledger = new ListLedger([Event(1, EventTypes.LaunchStarted), Event(2, EventTypes.ServiceRan), Event(170_000, EventTypes.LaunchStarted), Event(175_000, EventTypes.ServiceRan)]);

        var rows = await LedgerRows.Of(ledger, EventTypes.LaunchStarted, TestContext.Current.CancellationToken);

        Assert.Equal([1L, 170_000L], rows.Value.Select(static r => r.Sequence));
        Assert.Equal(2, ledger.Reads);   // the rows, then the empty read that ends the walk
    }
}
