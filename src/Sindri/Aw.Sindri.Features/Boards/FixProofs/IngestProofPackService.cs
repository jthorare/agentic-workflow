using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Takes a pack that was made outside Sindri, on the owner's word only. A run of the board's own command is signed in this process and never comes this way.</summary>
/// <param name="callers">Who asks.</param>
/// <param name="targets">The card's pull request.</param>
/// <param name="recorder">Writes the proof.</param>
/// <param name="ids">Names the pack.</param>
internal sealed class IngestProofPackService(ICallerContextAccessor callers, ProofTargets targets, ProofPackRecorder recorder, IIdGenerator ids)
    : IService<IngestProofPackRequest, ProveFixResult>
{
    public async ValueTask<Result<ProveFixResult>> Handle(IngestProofPackRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "handing in a proof") is { } refused)
        {
            return refused;
        }

        if (!request.OwnerAttest)
        {
            return SindriErrors.ProofHeadMismatch.With(
                "Sindri did not make this pack and nobody vouches for it "
                + "(fix: run 'sindri board card proof-run', or add --owner-attest when you checked it yourself)");
        }

        var target = await targets.Find(request.Card, head: null, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return target.Error;
        }

        var pack = Encoding.UTF8.GetBytes(request.Pack ?? string.Empty);
        var content = PackOutcomeExtractor.Extract(pack, target.Value.Card.Id, target.Value.Head);
        if (content.IsError)
        {
            return content.Error;
        }

        var run = ProofSources.OwnerName + ids.New<CommandId>().Value.ToString("N", CultureInfo.InvariantCulture);
        var source = new ProofPackSource(run, "The owner handed in this pack and vouched for it");
        return await recorder.Record(target.Value, pack, content.Value, source, cancellationToken).ConfigureAwait(false);
    }
}
