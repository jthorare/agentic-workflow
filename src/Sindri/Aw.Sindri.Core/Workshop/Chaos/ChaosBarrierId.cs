using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>Stable identifier for a named event-order barrier (1 to 64 printable non-whitespace characters).</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<ChaosBarrierId>))]
public readonly partial struct ChaosBarrierId : ITypedId<ChaosBarrierId, string>
{
    private static Validation Validate(string value) =>
        value is { Length: >= 1 and <= 64 } && value.All(static c => c is > ' ' and <= '~')
            ? Validation.Ok
            : Validation.Invalid("ChaosBarrierId must be 1..64 printable ASCII characters without whitespace.");
}
