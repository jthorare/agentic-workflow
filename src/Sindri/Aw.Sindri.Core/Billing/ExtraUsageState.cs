using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Billing;

/// <summary>Where a launch that reached the daily cap stands.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ExtraUsageState>))]
public enum ExtraUsageState
{
    /// <summary>The owner has not answered yet.</summary>
    Asking = 1,

    /// <summary>The owner paused it: no request of the launch goes out today.</summary>
    Paused = 2,

    /// <summary>Another agent takes the work over.</summary>
    Fallback = 3,

    /// <summary>One more request may go past the cap.</summary>
    Approved = 4,

    /// <summary>Nobody answered in time: the launch stays inside the cap.</summary>
    Unanswered = 5,
}
