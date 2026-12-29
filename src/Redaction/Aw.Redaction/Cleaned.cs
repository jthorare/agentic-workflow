namespace Aw.Redaction;

/// <summary>
/// A text that went through <see cref="RecordCleaner"/>. Only the cleaner makes one, so code that saves a record takes this type and a text
/// that no one cleaned doesn't compile there.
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
