namespace Aw.Redaction;

/// <summary>
/// A value produced by <see cref="RecordCleaner"/>, <see cref="SqlNormalizer"/> or <see cref="KeyedIdScrambler"/>.
/// A recorder can require this type to prevent accidental writes of raw strings.
/// </summary>
public sealed class Cleaned : IEquatable<Cleaned>
{
    internal Cleaned(string text)
    {
        Text = text;
    }

    /// <summary>The clean text.</summary>
    public string Text { get; }

    /// <inheritdoc/>
    public bool Equals(Cleaned? other) => other is not null && string.Equals(Text, other.Text, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as Cleaned);

    /// <inheritdoc/>
    public override int GetHashCode() => Text.GetHashCode(StringComparison.Ordinal);

    /// <inheritdoc/>
    public override string ToString() => Text;
}
