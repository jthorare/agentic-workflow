using System.Text.Json.Nodes;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>How a called run ended, or that it had not when the wait was over.</summary>
/// <param name="Status">'succeeded', 'failed', 'cancelled' or <see cref="StillRunning"/>.</param>
/// <param name="Outputs">The run's outputs, or null.</param>
/// <param name="Error">Why it failed, or null.</param>
public sealed record GraphCallEnd(string Status, JsonNode? Outputs, string? Error)
{
    /// <summary>The status of a run that had not ended when the wait was over.</summary>
    public const string StillRunning = "running";
}
