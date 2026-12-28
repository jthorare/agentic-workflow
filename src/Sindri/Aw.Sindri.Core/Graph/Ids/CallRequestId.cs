using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Graph.Ids;

/// <summary>A caller's own id of one workflow_call (issue 6774): 1 to 128 characters with no control characters. The same id gives the same run.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<CallRequestId>))]
public readonly partial struct CallRequestId : ITypedId<CallRequestId, string>
{
    private static Vogen.Validation Validate(string value) =>
        value.Length is > 0 and <= 128 && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl)
            ? Vogen.Validation.Ok
            : Vogen.Validation.Invalid("A request id is 1 to 128 characters with no control characters");
}
