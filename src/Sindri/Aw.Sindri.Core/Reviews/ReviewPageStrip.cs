using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Reviews;

/// <summary>One part of the summary strip.</summary>
/// <param name="Panel">The panel it jumps to.</param>
/// <param name="Text">Its words.</param>
public sealed record ReviewPageStrip(
    string Panel,
    string Text)
{
    /// <summary>The instant a time in the words stands for, so the app can say it in local time; null when they name none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? At { get; init; }
}
