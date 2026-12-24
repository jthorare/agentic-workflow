using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Ids;

/// <summary>
/// The sender's id of one message to the Mate: a lower-case UUID version 7. Such an id starts with its time, so ids sort by age as text, and an id older than
/// everything Sindri remembers can be told from a new one.
/// </summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<MateMessageId>))]
public readonly partial struct MateMessageId : ITypedId<MateMessageId, string>
{
    private static Validation Validate(string value) =>
        Guid.TryParseExact(value, "D", out var id) && id.Version == 7 && string.Equals(value, id.ToString("D"), StringComparison.Ordinal)
            ? Validation.Ok : Validation.Invalid("Use a lower-case UUID version 7.");
}
