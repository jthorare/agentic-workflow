using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Tests.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// #6637: the 'running-job' golden stands after the running job's first line, and the runner appends that line after the POST has answered. The
/// scenario waits for it: a head that merely stood still for one pass can be one event early.
/// </summary>
public sealed class RunningJobCatchUpTests
{
    private const long CursorAfterTheLine = 4;   // the golden's: the line is the last of the four events

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_running_job_read_waits_for_a_line_that_is_appended_late()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct, pump: false, more: static services =>
        {
            _ = services.AddSingleton<SqliteLedger>();
            _ = services.Replace(ServiceDescriptor.Singleton<ILedgerStore>(static sp => new LateLineLedger(sp.GetRequiredService<SqliteLedger>())));
        });

        using var body = JsonDocument.Parse(await JobScenarios.Body(host, "services", "running-job", ct));

        Assert.Equal(CursorAfterTheLine, body.RootElement.GetProperty("asOf").GetProperty("cursor").GetInt64());
    }

    /// <summary>A ledger that takes half a second to record a job's line, as a busy computer can.</summary>
    private sealed class LateLineLedger(ILedgerStore inner) : ILedgerStore
    {
        public async ValueTask<Result<LedgerAppend>> Append(LedgerEntry entry, LeaseGrant grant, CancellationToken cancellationToken)
        {
            if (string.Equals(entry.Envelope.Type, EventTypes.JobProgress, StringComparison.Ordinal))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), TimeProvider.System, cancellationToken);
            }

            return await inner.Append(entry, grant, cancellationToken);
        }

        public ValueTask<Result<IReadOnlyList<LedgerEvent>>> ReadAfter(long sequence, int max, CancellationToken cancellationToken) => inner.ReadAfter(sequence, max, cancellationToken);

        public ValueTask<Result<LedgerEvent?>> Latest(string type, CancellationToken cancellationToken) => inner.Latest(type, cancellationToken);

        public ValueTask<Result<LedgerEvent?>> ByKey(string idempotencyKey, CancellationToken cancellationToken) => inner.ByKey(idempotencyKey, cancellationToken);

        public ValueTask<Result<long>> Head(CancellationToken cancellationToken) => inner.Head(cancellationToken);

        public ValueTask<Result<SchemaStatus>> Schema(CancellationToken cancellationToken) => inner.Schema(cancellationToken);
    }
}
