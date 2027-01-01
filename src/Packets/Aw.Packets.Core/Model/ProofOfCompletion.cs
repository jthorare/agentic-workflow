using System.Text.Json.Serialization;

namespace Aw.Packets.Core.Model;

/// <summary>Deterministic proof criteria that close a stage, plus optional human judgment checks.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProofOfCompletion
{
    /// <summary>Required deterministic proof criteria (command, test suite, benchmark budget, or pack.json at HEAD).</summary>
    public required IReadOnlyList<string> Objective { get; init; }

    /// <summary>Optional human visual or UX judgment criteria.</summary>
    public IReadOnlyList<string> Subjective { get; init; } = [];
}
