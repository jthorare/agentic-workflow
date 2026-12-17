using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Ids;

/// <summary>A board card's id (boards spec, views.db 0018): 1 to 128 of letters, digits, '.', '_', ':' and '-', starting with a letter or digit, with no '..'.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<BoardCardId>))]
public readonly partial struct BoardCardId : ITypedId<BoardCardId, string>
{
    private static Validation Validate(string value) =>
        Shape.IsMatch(value) ? Validation.Ok : Validation.Invalid("A board card id is 1 to 128 of letters, digits, '.', '_', ':' or '-', starting with a letter or digit and with no '..'");

    [GeneratedRegex("^(?!.*\\.\\.)[A-Za-z0-9][A-Za-z0-9._:-]{0,127}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shape { get; }
}
