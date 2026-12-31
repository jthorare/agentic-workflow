namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>
/// A pointer to a secret held outside the profile (context spec §4 "Secrets", §8.8): 'env:NAME',
/// 'file:/absolute/path', 'keychain:&lt;service&gt;/&lt;account&gt;' or 'op:&lt;vault&gt;/&lt;item&gt;/&lt;field&gt;'.
/// The target is not secret; the value it points at is.
/// </summary>
public sealed record SecretPointer
{
    public SecretScheme Scheme { get; init; }
    public string Target { get; init; } = string.Empty;

    /// <inheritdoc />
    public override string ToString() => "SecretPointer(hidden)";
}
