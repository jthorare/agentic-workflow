using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The 'boards.hostPressure:' block (#7566): how busy this computer may be before a column's next agent waits. Each number has a default, and 0 turns its check off.
/// The memory check has its key already: 'workflow.agent.minFreeMemory'.</summary>
/// <param name="MaxSwapOutMiB">MiB a second written to swap.</param>
/// <param name="MaxLoadPercent">The one-minute load average, in percent of the CPUs: 200 is two runnable processes for each CPU.</param>
/// <param name="MaxHeavyWaiting">Builds and tests that wait for a slot of the 'heavy' lock.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BoardHostPressureSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MaxSwapOutMiB = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MaxLoadPercent = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MaxHeavyWaiting = null)
{
    /// <summary>The swap rate when the profile names none.</summary>
    public const int DefaultMaxSwapOutMiB = 32;

    /// <summary>The load when the profile names none.</summary>
    public const int DefaultMaxLoadPercent = 200;

    /// <summary>The waiting builds when the profile names none.</summary>
    public const int DefaultMaxHeavyWaiting = 6;
}
