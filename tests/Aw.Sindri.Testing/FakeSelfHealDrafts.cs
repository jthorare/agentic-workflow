using Aw.Kernel;
using Aw.Sindri.Core.Health;

namespace Aw.Sindri.Testing;

/// <summary>An <see cref="ISelfHealDrafts"/> that keeps its drafts in memory, under a made-up folder.</summary>
public sealed class FakeSelfHealDrafts : ISelfHealDrafts
{
    /// <summary>The folder the paths name.</summary>
    public const string Folder = "/state/self-heal/drafts";

    private readonly Dictionary<string, string> _drafts = new(StringComparer.Ordinal);

    /// <summary>The drafts by file name.</summary>
    public IReadOnlyDictionary<string, string> Drafts => _drafts;

    /// <inheritdoc/>
    public ValueTask<Result<SelfHealDraftSaved>> Save(string name, string body, CancellationToken cancellationToken)
    {
        var created = _drafts.TryAdd(name, body);
        return ValueTask.FromResult<Result<SelfHealDraftSaved>>(new SelfHealDraftSaved(Folder + "/" + name, created));
    }
}
