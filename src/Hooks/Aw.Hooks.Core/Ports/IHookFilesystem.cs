using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Core.Ports;

/// <summary>Filesystem operations required by hook adapters and the PR 1–2 exec bridge.</summary>
public interface IHookFilesystem
{
    /// <summary>Resolves and validates that <paramref name="scriptPath"/> lies inside the installed hooks directory.</summary>
    /// <param name="scriptPath">Bare script name or absolute path.</param>
    /// <returns>Resolution outcome.</returns>
    public ScriptResolution ResolveHookScript(string scriptPath);

    /// <summary>Checks whether <paramref name="directoryPath"/> exists as a directory.</summary>
    /// <param name="directoryPath">Candidate working directory.</param>
    /// <returns>True when the directory exists.</returns>
    public bool DirectoryExists(string? directoryPath);

    /// <summary>Reads the last assistant text message from a Cursor JSONL transcript (tail up to 1 MiB).</summary>
    /// <param name="transcriptPath">Path to the transcript file.</param>
    /// <returns>Extracted assistant text, or null when unavailable.</returns>
    public string? ReadLastCursorAssistantText(string? transcriptPath);

    /// <summary>Optionally captures the raw host payload when 'AW_HOOK_CAPTURE_DIR' is configured.</summary>
    /// <param name="provider">Host provider.</param>
    /// <param name="rawPayload">Raw stdin text.</param>
    public void CaptureRawPayload(ProviderKind provider, string rawPayload);
}
