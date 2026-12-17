using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Health;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.WriteSelfHealDraft;

/// <summary>
/// 'sindri self-heal draft' (Boards spec PR 9 item 3, Tier 2): scrubs the failure through Aw.Redaction and writes it as a local draft
/// under '$AW_STATE_DIR/self-heal/drafts/', named by the hash of the scrubbed text, so the same failure gives one file. An expected
/// refusal gets no draft. Runs in process; never posts anything and never starts the control plane.
/// </summary>
/// <param name="scrubber">Redacts secrets.</param>
/// <param name="drafts">The drafts folder.</param>
internal sealed class WriteSelfHealDraftService(ITextScrubber scrubber, ISelfHealDrafts drafts) : IService<WriteSelfHealDraftRequest, WriteSelfHealDraftResponse>
{
    public async ValueTask<Result<WriteSelfHealDraftResponse>> Handle(WriteSelfHealDraftRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Failure))
        {
            return SindriErrors.InvalidInput.With("self-heal draft: no failure text on standard input");
        }

        if (SelfHealDraft.ExpectedRefusal(request.Failure) is { } refusal)
        {
            return new WriteSelfHealDraftResponse(Path: null, Created: false, Refusal: refusal);
        }

        var scrubbed = scrubber.Scrub(request.Failure);
        var saved = await drafts.Save(SelfHealDraft.Name(scrubbed), SelfHealDraft.Body(scrubbed), cancellationToken).ConfigureAwait(false);
        return saved.IsError ? saved.Error : new WriteSelfHealDraftResponse(saved.Value.Path, saved.Value.Created, Refusal: null);
    }
}
