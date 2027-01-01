using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Hooks.Core.Ids;

/// <summary>
/// A path-safe ASCII identifier matching '^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$' (128-char cap).
/// Used for session IDs, hook names, and file-backed hook state identifiers.
/// </summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<SafeId>))]
public readonly partial struct SafeId : ITypedId<SafeId, string>
{
    /// <summary>Maximum allowed character length for a <see cref="SafeId"/>.</summary>
    public const int MaxLength = 128;

    /// <summary>Checks whether <paramref name="value"/> conforms to the <see cref="SafeId"/> grammar.</summary>
    /// <param name="value">The candidate identifier text.</param>
    /// <returns>True when the value is non-empty, ASCII, starts with an alphanumeric character, and has length at most 128.</returns>
    public static bool IsValid(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength)
        {
            return false;
        }

        if (!IsAsciiAlphaNum(value[0]))
        {
            return false;
        }

        for (var i = 1; i < value.Length; i++)
        {
            var c = value[i];
            if (!IsAsciiAlphaNum(c) && c is not ('.' or '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAsciiAlphaNum(char c) =>
        char.IsAsciiLetter(c) || char.IsAsciiDigit(c);

    private static Validation Validate(string value) =>
        IsValid(value)
            ? Validation.Ok
            : Validation.Invalid("SafeId must match ^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$");
}
