namespace Aw.Sindri.Core.Events;

/// <summary>The daily cap's event types (issue 5696), split out of EventTypes for its file-length limit.</summary>
public static partial class EventTypes
{
    /// <summary>A launch's request did not fit the daily cap, and the owner is asked.</summary>
    public const string QuotaAlert = "quota.alert";

    /// <summary>The owner answered: pause, fall back or approve.</summary>
    public const string QuotaDecision = "quota.decision";
}
