using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What an 'ask_owner' node hands on.</summary>
/// <param name="Outputs">'answer' and 'answeredBy'.</param>
/// <param name="Branch">'answered' or 'timeout'.</param>
public sealed record AskOwnerOutcome(JsonObject Outputs, string Branch)
{
    // why: the default encoder writes 6 bytes for each non-ASCII character, and a node's output is cut at 64 KB
    private static readonly JsonSerializerOptions _readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The outputs as the node stores them.</summary>
    /// <returns>The JSON text.</returns>
    public string OutputJson() => Outputs.ToJsonString(_readable);
}
