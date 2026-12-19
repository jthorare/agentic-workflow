using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>
/// Names one computer on this phone: 1 to 64 letters, digits or hyphens. It keys the stored secrets and it ends the comment of the key line
/// the phone adds on the computer (<c>sindri-phone:&lt;id&gt;</c>), so it never holds a character the shell commands would have to quote.
/// </summary>
public readonly record struct ComputerId
{
    private const int MaxLength = 64;

    private readonly string? _value;

    private ComputerId(string value)
    {
        _value = value;
    }

    /// <summary>Gets the id text; empty for a default value.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>Checks the text and makes the id.</summary>
    /// <param name="text">The id text.</param>
    /// <returns>The id, or the refusal.</returns>
    public static Result<ComputerId> Create(string? text) =>
        text is { Length: > 0 and <= MaxLength } && text.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-')
            ? new ComputerId(text)
            : RemoteLinkErrors.Invalid.With("a computer id is 1 to 64 letters, digits or hyphens");

    /// <inheritdoc />
    public override string ToString() => Value;
}
