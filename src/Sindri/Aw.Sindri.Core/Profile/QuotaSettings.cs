using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>Set autoPivotEnabled to false to disable automatic agent switches.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuotaSettings(bool AutoPivotEnabled = true);
