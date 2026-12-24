using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Ids;

/// <summary>
/// One recheck delivery's id (issue 5222, PR 14): the forge delivery, a Recheck press or a poll tick. A redelivery carries the
/// same id. 1 to 200 of letters, digits, '.', '_', ':', '#', '/' and '-', starting with a letter or digit.
/// </summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<RecheckDeliveryId>))]
public readonly partial struct RecheckDeliveryId : ITypedId<RecheckDeliveryId, string>
{
    private static Validation Validate(string value) =>
        Shape.IsMatch(value) ? Validation.Ok : Validation.Invalid("A recheck delivery id is 1 to 200 of letters, digits, '.', '_', ':', '#', '/' or '-', starting with a letter or digit");

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._:#/-]{0,199}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shape { get; }
}
