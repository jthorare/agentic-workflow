using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Core.Ports;

/// <summary>Filesystem operations required by the protocol codecs.</summary>
public interface IHookFilesystem
{
    /// <summary>Reads the last assistant text message from a Cursor JSONL transcript (tail up to 1 MiB).</summary>
    /// <param name="transcriptPath">Path to the transcript file.</param>
    /// <returns>Extracted assistant text, or null when unavailable.</returns>
    public string? ReadLastCursorAssistantText(string? transcriptPath);

    /// <summary>Optionally captures the raw host payload when 'AW_HOOK_CAPTURE_DIR' is configured.</summary>
    /// <param name="provider">Host provider.</param>
    /// <param name="rawPayload">Raw stdin text.</param>
    public void CaptureRawPayload(ProviderKind provider, string rawPayload);
}
