using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Messages;

/// <summary>How much of a thread the store holds (messages spec W10): an unread thread never shows as caught up.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ThreadCompleteness>))]
public enum ThreadCompleteness
{
    /// <summary>The root is stored in full and every reply Slack counts is stored.</summary>
    Complete = 0,

    /// <summary>The root is known only from a search hit, or was never fetched.</summary>
    Partial = 1,

    /// <summary>Slack counts more replies than the store holds.</summary>
    Behind = 2,
}
