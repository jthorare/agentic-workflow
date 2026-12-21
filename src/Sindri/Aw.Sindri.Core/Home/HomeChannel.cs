using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Home;

/// <summary>
/// Which queue a Home row belongs to (control-plane hardening PR 2, #5511). The owner queue holds what only the person at the keyboard settles. The minion queue holds routine
/// coordination between agents (a lane down, a lane at its recycle mark): it never counts in "Needs you" and is read on its own (GET /sindri/home?channel=minion).
/// </summary>
[JsonConverter(typeof(StrictEnumConverter<HomeChannel>))]
public enum HomeChannel
{
    /// <summary>The owner's queue. The default, so a row written before the split reads as the owner's.</summary>
    [JsonStringEnumMemberName("owner")]
    Owner,

    /// <summary>Routine agent-to-agent coordination.</summary>
    [JsonStringEnumMemberName("minion")]
    Minion,
}
