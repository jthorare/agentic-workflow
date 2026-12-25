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
        CanonicalUuid.Is(value) ? Validation.Ok : Validation.Invalid("Use a nonempty, lower-case request UUID.");
}
