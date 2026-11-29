using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Judge.Core.Ids;

/// <summary>
/// HookCall: the hook call a judge run came from, as the hook wrapper exports it in AW_HOOK_CALL: '&lt;session id&gt;:&lt;pid&gt;:&lt;t0&gt;'
/// (issue 4256). It joins a decision to the hook-cost record of the same call; it holds ids and a start time, never text.
/// </summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<HookCall>))]
public readonly partial struct HookCall : ITypedId<HookCall, string>
{
    private static Validation Validate(string value) =>
        value.Length <= 4096 ? Validation.Ok : Validation.Invalid("HookCall must be at most 4096 characters");
}
