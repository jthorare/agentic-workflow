using Aw.Kernel;
using Aw.Sindri.Core.Health;

namespace Aw.Sindri.Testing;

/// <summary>An <see cref="ISelfHealDrafts"/> that keeps its drafts in memory, under a made-up folder.</summary>
public sealed class FakeSelfHealDrafts : ISelfHealDrafts
{
    /// <summary>The folder the paths name.</summary>
    public const string Folder = "/state/self-heal/drafts";

    private readonly Dictionary<string, string> _drafts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _written = new(StringComparer.Ordinal);

    /// <summary>The drafts by file name.</summary>
    public IReadOnlyDictionary<string, string> Drafts => _drafts;

    /// <summary>The time the next first save of a name is written at.</summary>
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;

    /// <summary>True makes the folder one that can't be listed.</summary>
    public bool Unreadable { get; set; }

    /// <inheritdoc/>
    public ValueTask<Result<SelfHealDraftSaved>> Save(string name, string body, CancellationToken cancellationToken)
    {
        var created = _drafts.TryAdd(name, body);
        if (created)
        {
            _written[name] = Now;
        }

        return ValueTask.FromResult<Result<SelfHealDraftSaved>>(new SelfHealDraftSaved(Folder + "/" + name, created));
    }

    /// <inheritdoc/>
    public ValueTask<SelfHealDraftsStatus> Status(CancellationToken cancellationToken)
    {
        if (Unreadable)
        {
            return ValueTask.FromResult(new SelfHealDraftsStatus(0, NewestAt: null, Folder, Unreadable: true));
        }

        var times = _written.Where(static w => SelfHealDraft.IsName(w.Key)).Select(static w => w.Value).ToList();
        return ValueTask.FromResult(new SelfHealDraftsStatus(times.Count, times.Count == 0 ? null : times.Max(), Folder));
    }
}
