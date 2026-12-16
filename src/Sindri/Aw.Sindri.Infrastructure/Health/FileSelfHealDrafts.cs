using Aw.Kernel;
using Aw.Sindri.Core.Health;

namespace Aw.Sindri.Infrastructure.Health;

/// <summary>The drafts as files in one folder ('$AW_STATE_DIR/self-heal/drafts/'), the folder 0700 and each draft 0600.</summary>
/// <param name="folder">The drafts folder.</param>
internal sealed class FileSelfHealDrafts(string folder) : ISelfHealDrafts
{
    public ValueTask<Result<SelfHealDraftSaved>> Save(string name, string body, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"{folder}{name}{body}");
}
