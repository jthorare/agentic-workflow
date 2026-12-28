using System.Text.Json;

namespace Aw.Transcripts.Infrastructure.Wire;

/// <summary>What a Claude Code 'attachment' line carries. Only a 'queued_command' is read: a message that waited while the agent worked.</summary>
internal sealed record ClaudeAttachment
{
    public string? Type { get; init; }

    /// <summary>The message: a string or an array of blocks (ContentBlocks reads it).</summary>
    public JsonElement? Prompt { get; init; }

    /// <summary>'prompt' for a message, 'task-notification' and others for the harness's own.</summary>
    public string? CommandMode { get; init; }

    public bool? IsMeta { get; init; }

    public WireOrigin? Origin { get; init; }
}
