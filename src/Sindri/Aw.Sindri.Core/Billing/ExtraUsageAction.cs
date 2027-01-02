using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Billing;

/// <summary>What the owner answers, the safest first.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ExtraUsageAction>))]
public enum ExtraUsageAction
{
    /// <summary>Send nothing more of this launch today.</summary>
    Pause = 1,

    /// <summary>Let another agent go on.</summary>
    Fallback = 2,

    /// <summary>Let one request go past the cap.</summary>
    Approve = 3,
}
