using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>'messages.send' (messages spec §9.7): the daily caps on workflow sends.</summary>
/// <param name="DailyCap">Sends a day per workflow; default 20.</param>
/// <param name="DailyCapWorkspace">Sends a day for all workflows together; default 40, never below <paramref name="DailyCap"/>.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MessagesSendSettings([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DailyCap = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DailyCapWorkspace = null);
