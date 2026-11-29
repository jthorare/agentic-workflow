using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Judge.Core.Ids;

/// <summary>
/// HookCall: the hook call a judge run came from, as the hook wrapper exports it in AW_HOOK_CALL: '&lt;session id&gt;:&lt;pid&gt;:&lt;t0&gt;'
/// (issue 4256). It joins a decision to the hook-cost record of the same call; it holds ids and a start time, never text.
/// The session id is 1 to 128 of [A-Za-z0-9._-], the pid 1 to 10 digits with no leading 0, t0 whole seconds (1 to 20 digits)
/// with an optional '.' and 1 to 9 digits of fraction (bash's EPOCHREALTIME). Anything else is refused.
/// </summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<HookCall>))]
public readonly partial struct HookCall : ITypedId<HookCall, string>
{
    private const int MaxSession = 128;

    private static Validation Validate(string value) =>
        WellFormed(value) ? Validation.Ok : Validation.Invalid("HookCall must be '<session id>:<pid>:<t0>'");

    private static bool WellFormed(string value)
    {
        var parts = value.Split(':');
        return parts.Length == 3 && Session(parts[0]) && Pid(parts[1]) && Start(parts[2]);
    }

    private static bool Session(string sid) =>
        sid.Length is > 0 and <= MaxSession && sid.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    private static bool Pid(string pid) => Digits(pid, 1, 10) && pid[0] != '0';

    private static bool Start(string t0)
    {
        var dot = t0.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? Digits(t0, 1, 20) : Digits(t0[..dot], 1, 20) && Digits(t0[(dot + 1)..], 1, 9);
    }

    private static bool Digits(string text, int min, int max) =>
        text.Length >= min && text.Length <= max && text.All(char.IsAsciiDigit);
}
