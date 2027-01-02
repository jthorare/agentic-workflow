using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Contracts.Ids;

/// <summary>The string carried on the wire for RecordKey. The domain validates it when binding a command.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<RecordKey>))]
public readonly partial struct RecordKey : ITypedId<RecordKey, string>
{
    private static Validation Validate(string value) =>
        string.IsNullOrEmpty(value) ? Validation.Invalid("An id cannot be empty.") : Validation.Ok;
}
