using Aw.Kernel;
using Aw.Kernel.Services;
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
    public ValueTask<Result<WriteSelfHealDraftResponse>> Handle(WriteSelfHealDraftRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"{scrubber}{drafts}");
}
