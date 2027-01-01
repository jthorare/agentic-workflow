using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Workshop.Personas;

/// <summary>Stable identifier for one side-by-side workshop persona session (1 to 64 printable non-whitespace characters).</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<PersonaId>))]
public readonly partial struct PersonaId : ITypedId<PersonaId, string>
{
    private static Validation Validate(string value) =>
        value is { Length: >= 1 and <= 64 } && value.All(static c => c is > ' ' and <= '~')
            ? Validation.Ok
            : Validation.Invalid("PersonaId must be 1..64 printable ASCII characters without whitespace.");
}
