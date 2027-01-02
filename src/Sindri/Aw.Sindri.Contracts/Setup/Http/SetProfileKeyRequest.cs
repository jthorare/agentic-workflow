namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>Set one scalar key of the live profile ('sindri profile set', #1740); it checks the edited profile before writing and never approves.</summary>
/// <param name="Key">The dotted key, such as `context.models.labeling.pick`.</param>
/// <param name="Value">The value as typed.</param>
public sealed record SetProfileKeyRequest(string Key, string Value)
{
    /// <inheritdoc />
    public override string ToString() => "SetProfileKeyRequest(hidden)";
}
