namespace Aw.RemoteLink.Core;

/// <summary>The one-time pair code the computer printed. It goes from the computer's shell to the pair call and nowhere else.</summary>
/// <param name="Value">The secret text.</param>
public sealed record PairCode(string Value)
{
    /// <inheritdoc />
    public override string ToString() => "PairCode(hidden)";
}
