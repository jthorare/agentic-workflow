using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>The install id of one Sindri home: 32 hex characters, kept in lower case. A Sindri that names another one than the pinned one is another computer's Sindri.</summary>
public readonly record struct InstallId
{
    private const int HexLength = 32;

    private readonly string? _value;

    private InstallId(string value)
    {
        _value = value;
    }

    /// <summary>Gets the id text; empty for a default value.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>Checks the text and makes the id.</summary>
    /// <param name="text">The id text.</param>
    /// <returns>The id, or the refusal.</returns>
    public static Result<InstallId> Create(string? text) =>
        text is { Length: HexLength } && text.All(char.IsAsciiHexDigit)
            ? new InstallId(text.ToLowerInvariant())
            : RemoteLinkErrors.Invalid.With("an install id is 32 hex characters");

    /// <inheritdoc />
    public override string ToString() => Value;
}
