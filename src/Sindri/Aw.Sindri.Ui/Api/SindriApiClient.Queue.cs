using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Ui.Api;

/// <summary>The queue read (<see cref="SindriApiClient"/>, continued): conditional on the tag of the last view, so an unchanged queue costs a 304 and keeps the view the app holds (#2862).</summary>
internal sealed partial class SindriApiClient
{
    // The last queue view that was settled, with the tag the server answered it with; a 304 answers it again.
    private HeldQueue? _queue;

    private sealed record HeldQueue(Uri Api, string Tag, QueueView View);

    private HeldQueue? QueueHeldFor(Uri api) => _queue is { } last && last.Api == api ? last : null;

    /// <inheritdoc />
    public async Task<Result<QueueView>> Queue(Uri api, CancellationToken cancellationToken)
    {
        var held = QueueHeldFor(api);
        var tagged = new Tagged(held?.Tag);
        var read = await Call<QueueView>(api, HttpMethod.Get, SindriRoutes.Queue, cancellationToken, new CallOptions(View: true,
            Tagged: tagged)).ConfigureAwait(false);
        if (tagged.Unchanged && held is not null)
        {
            return held.View;
        }

        if (read.IsSuccess)
        {
            // The tag leaves the cursor out, so only a settled view is kept: a 304 for a moving one would freeze its progress and its time.
            var asOf = read.Value.AsOf;
            _queue = tagged.Served is { } tag && !asOf.Rebuilding && asOf.Cursor >= asOf.LedgerHead ? new HeldQueue(api, tag, read.Value) : null;
        }

        return read;
    }
}
