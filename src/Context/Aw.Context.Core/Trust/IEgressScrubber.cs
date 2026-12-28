namespace Aw.Context.Core.Trust;

/// <summary>
/// Scrubs one output field before it is serialized (spec §7 egress): CLI, HTTP and MCP output all reach a model. A
/// field the scrubber blocks becomes '[REDACTED:blocked]' in that field only, so the response stays valid JSON; it
/// never falls back to the unscrubbed value.
/// </summary>
public interface IEgressScrubber
{
    /// <summary>Scrubs <paramref name="value"/>.</summary>
    /// <param name="value">One field's text.</param>
    /// <returns>The scrubbed field.</returns>
    public ScrubbedField Scrub(string value);

    /// <summary>Whether a field or property of this name holds a secret whatever its value looks like (Aw.Redaction's one rule).</summary>
    /// <param name="name">The name.</param>
    /// <returns>True when the value under it is a secret.</returns>
    public bool IsSecretName(string name);
}
