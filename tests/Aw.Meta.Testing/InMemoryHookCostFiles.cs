using Aw.Kernel;
using Aw.Meta.Core.HookCosts;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Testing;

/// <summary>The in-memory IHookCostFiles: the one fake, kept honest by HookCostFilesContract.</summary>
public sealed class InMemoryHookCostFiles : IHookCostFiles
{
    private readonly Dictionary<string, (string Text, DateTimeOffset Modified)> _files = new(StringComparer.Ordinal);

    /// <summary>How often a session's file was read.</summary>
    public int Reads { get; private set; }

    /// <summary>Writes a session's file.</summary>
    /// <param name="session">The file's name without .jsonl.</param>
    /// <param name="text">The file's text.</param>
    /// <param name="modified">When it was last written; <see cref="A.T0"/> when not given.</param>
    public void Put(string session, string text, DateTimeOffset? modified = null) => _files[session] = (text, modified ?? A.T0);

    /// <summary>Removes a session's file, as the 14-day sweep does.</summary>
    /// <param name="session">The file's name without .jsonl.</param>
    public void Remove(string session) => _ = _files.Remove(session);

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<HookCostFile>>> List(CancellationToken cancellationToken) =>
        Done.Of<IReadOnlyList<HookCostFile>>([.. _files.Where(static f => Usable(f.Key, f.Value.Text)).Select(static f => new HookCostFile(f.Key, f.Value.Modified) { Size = System.Text.Encoding.UTF8.GetByteCount(f.Value.Text) }).OrderBy(static f => f.Session, StringComparer.Ordinal)]);

    /// <inheritdoc />
    public ValueTask<Result<string?>> Read(string session, CancellationToken cancellationToken)
    {
        Reads++;
        return Done.Of(_files.TryGetValue(session, out var file) && Usable(session, file.Text) ? file.Text : null);
    }

    private static bool Usable(string session, string text) => HookCostSession.IsValid(session) && text.Length > 0;
}
