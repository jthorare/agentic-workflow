namespace Aw.RemoteLink.Core;

/// <summary>The computer's password. The phone uses it once to add its own key and never keeps it.</summary>
/// <param name="Value">The secret text.</param>
public sealed record LinkPassword(string Value)
{
    /// <inheritdoc />
    public override string ToString() => "LinkPassword(hidden)";
}
