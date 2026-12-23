using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Ids;

/// <summary>A canonical, nonempty reply UUID.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<BoardReplyId>))]
public readonly partial struct BoardReplyId : ITypedId<BoardReplyId, string>
{
    private static Validation Validate(string value) =>
        Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty && string.Equals(value, id.ToString("D"), StringComparison.Ordinal)
            ? Validation.Ok : Validation.Invalid("Use a nonempty, lower-case reply UUID.");
}
