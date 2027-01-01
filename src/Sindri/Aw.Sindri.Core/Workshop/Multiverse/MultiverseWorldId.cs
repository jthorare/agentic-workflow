using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Stable identifier for one branch world participating in a Multiverse session (1 to 64 printable non-whitespace characters).</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<MultiverseWorldId>))]
public readonly partial struct MultiverseWorldId : ITypedId<MultiverseWorldId, string>
{
    private static Validation Validate(string value) =>
        value is { Length: >= 1 and <= 64 } && value.All(static c => c is > ' ' and <= '~')
            ? Validation.Ok
            : Validation.Invalid("MultiverseWorldId must be 1..64 printable ASCII characters without whitespace.");
}
