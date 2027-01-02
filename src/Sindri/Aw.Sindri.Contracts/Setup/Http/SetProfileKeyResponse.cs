namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>What 'profile set' did.</summary>
/// <param name="Path">The profile file.</param>
/// <param name="Key">The dotted key.</param>
/// <param name="Value">The value as typed.</param>
/// <param name="Changed">False when the key already had that value and the file was left alone.</param>
public sealed record SetProfileKeyResponse(string Path, string Key, string Value, bool Changed)
{
    /// <inheritdoc />
    public override string ToString() => "SetProfileKeyResponse(hidden)";
}
