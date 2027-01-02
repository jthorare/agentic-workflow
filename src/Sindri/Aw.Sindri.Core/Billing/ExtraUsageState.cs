using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Billing;

/// <summary>Where a launch that reached the daily cap stands.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ExtraUsageState>))]
public enum ExtraUsageState
{
    /// <summary>The owner has not answered yet.</summary>
    Asking = 1,

    /// <summary>Nothing more is spent: the owner said so, or nobody answered in time.</summary>
    Paused = 2,

    /// <summary>Another agent takes the work over.</summary>
    Fallback = 3,

    /// <summary>One more request may go past the cap.</summary>
    Approved = 4,
}
