using Aw.Kernel;

namespace Aw.Meta.Core.Ports;

/// <summary>The hook cost records the hooks write, one file per session ($AW_STATE_DIR/hook-costs/; docs/hooks/hook-costs.md). Meta only reads them.</summary>
public interface IHookCostFiles
{
    /// <summary>Lists the session files: regular, non-empty files only, never a symlink, each named by a session id or _nosid.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The files (empty when the folder is missing), or an error when the folder can't be listed.</returns>
    public ValueTask<Result<IReadOnlyList<HookCostFile>>> List(CancellationToken cancellationToken);

    /// <summary>Reads one session's file as text.</summary>
    /// <param name="session">The file's name without .jsonl.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The file's text, or null when the session has no file that <see cref="List"/> would name.</returns>
    public ValueTask<Result<string?>> Read(string session, CancellationToken cancellationToken);
}
