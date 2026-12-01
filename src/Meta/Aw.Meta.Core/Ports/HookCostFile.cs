namespace Aw.Meta.Core.Ports;

/// <summary>One session's hook cost file ($AW_STATE_DIR/hook-costs/&lt;session&gt;.jsonl).</summary>
/// <param name="Session">The file's name without .jsonl: the session id, or _nosid for calls with none.</param>
/// <param name="Modified">When the file was last written.</param>
public sealed record HookCostFile(string Session, DateTimeOffset Modified)
{
    /// <summary>The file's size in bytes. The hooks only append, so a file of the same size holds the same lines.</summary>
    public long Size { get; init; }
}
