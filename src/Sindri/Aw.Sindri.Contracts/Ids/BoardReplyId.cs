using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Contracts.Ids;

/// <summary>The string carried on the wire for BoardReplyId. The domain validates it when binding a command.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<BoardReplyId>))]
public readonly partial struct BoardReplyId : ITypedId<BoardReplyId, string>
{
    private static Validation Validate(string value) =>
        string.IsNullOrEmpty(value) ? Validation.Invalid("An id cannot be empty.") : Validation.Ok;
}
