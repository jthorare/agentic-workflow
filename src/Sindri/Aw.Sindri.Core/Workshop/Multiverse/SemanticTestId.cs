using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Typed wrapper for a DOM data-testid semantic anchor (1 to 128 non-empty characters).</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<SemanticTestId>))]
public readonly partial struct SemanticTestId : ITypedId<SemanticTestId, string>
{
    private static Validation Validate(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 128
            ? Validation.Ok
            : Validation.Invalid("SemanticTestId must be 1..128 non-whitespace characters.");
}
