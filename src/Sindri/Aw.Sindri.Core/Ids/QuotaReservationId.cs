using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Ids;

/// <summary>A reservation against the daily cap (SND-QUOTA-*): 1 to 64 characters, no spaces.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<QuotaReservationId>))]
public readonly partial struct QuotaReservationId : ITypedId<QuotaReservationId, string>
{
    private static Validation Validate(string value) =>
        value.Length is > 0 and <= 64 && !value.Any(char.IsWhiteSpace)
            ? Validation.Ok
            : Validation.Invalid("A quota reservation id is 1 to 64 characters with no spaces");
}
