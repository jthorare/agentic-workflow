using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Graph.Ids;

/// <summary>An agent timer's id, 'tmr_' and a hash of the run, node, item and key it was armed with.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<WorkflowTimerId>))]
public readonly partial struct WorkflowTimerId : ITypedId<WorkflowTimerId, string>
{
    // why: any stored or in-flight text reads back; a stricter shape could strand a timer a running workflow already holds
    private static Vogen.Validation Validate(string value) =>
        value.Length > 0 ? Vogen.Validation.Ok : Vogen.Validation.Invalid("A timer id is not empty");
}
