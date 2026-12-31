namespace Aw.Sindri.Contracts;

/// <summary>Why an Open would fail now.</summary>
/// <param name="Code">The SND-LAUNCH code.</param>
/// <param name="Detail">The fix.</param>
public sealed record LaunchBlockerView(string Code, string Detail)
{
    /// <inheritdoc />
    public override string ToString() => "LaunchBlockerView(hidden)";
}
