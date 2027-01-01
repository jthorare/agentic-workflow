namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>One credential-free item row displayed in a WidgetKit timeline entry (D5 unredacted work title scrubbed via <see cref="Redaction.IRedactor"/>).</summary>
/// <param name="Id">Stable item, PR, or board card identifier.</param>
/// <param name="Title">Scrubbed work title.</param>
/// <param name="Subtitle">Optional scrubbed secondary line (e.g. repo or column).</param>
/// <param name="Urgency">Optional urgency token ('pulse', 'colour', or 'calm').</param>
/// <param name="HighRisk">True when the item requires foreground biometric confirmation.</param>
/// <param name="ComputerId">Owning computer id, populated for aggregate 'All Computers (Urgent)' rows.</param>
/// <param name="ComputerName">Scrubbed owning computer name, populated for aggregate rows.</param>
public sealed record WidgetItemSummary(
    string Id,
    string Title,
    string? Subtitle = null,
    string? Urgency = null,
    bool HighRisk = false,
    string? ComputerId = null,
    string? ComputerName = null);
