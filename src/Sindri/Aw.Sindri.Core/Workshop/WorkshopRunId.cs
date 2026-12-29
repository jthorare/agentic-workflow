using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Workshop;

/// <summary>One run of a repo's app: 32 hex digits, so it can't be found by chance in another program's environment.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<WorkshopRunId>))]
public readonly partial struct WorkshopRunId : ITypedId<WorkshopRunId, string>
{
    private static Validation Validate(string value) =>
        value is { Length: 32 } && value.All(char.IsAsciiHexDigitLower) ? Validation.Ok : Validation.Invalid("WorkshopRunId is 32 lowercase hex digits");
}
