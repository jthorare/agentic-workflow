using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Ids;

/// <summary>The id a caller gives one call of the merge step: a nonempty, lower-case UUID.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<MergeRequestId>))]
public readonly partial struct MergeRequestId : ITypedId<MergeRequestId, string>
{
    private static Validation Validate(string value) =>
        Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty && string.Equals(value, id.ToString("D"), StringComparison.Ordinal)
            ? Validation.Ok : Validation.Invalid("Use a nonempty, lower-case request UUID.");
}
