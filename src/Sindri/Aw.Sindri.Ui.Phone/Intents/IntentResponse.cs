namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>UTF-8 JSON response envelope returned across the C ABI boundary by <see cref="IntentBridgeMarshaling"/>.</summary>
/// <param name="Ok">True when the intent completed or handed off cleanly; false on refusal or transport failure.</param>
/// <param name="Spoken">Natural spoken summary scrubbed via <see cref="Redaction.IRedactor"/> and capped at 280 characters.</param>
public sealed record IntentResponse(bool Ok, string Spoken)
{
    /// <summary>Gets the stable error code when <see cref="Ok"/> is false, or null.</summary>
    public string? ErrorCode { get; init; }

    /// <summary>Gets a value indicating whether the caller must open the main app behind LockGate / IAppLock.</summary>
    public bool RequiresForeground { get; init; }

    /// <summary>Gets why foreground confirmation is required (e.g. 'high_risk', 'lock_on', 'board_automation', 'start_agent', 'open_app').</summary>
    public string? ForegroundReason { get; init; }

    /// <summary>Gets the resolved target computer id, when known.</summary>
    public string? ComputerId { get; init; }

    /// <summary>Gets the scrubbed target computer display name, when known.</summary>
    public string? ComputerName { get; init; }

    /// <summary>Gets the foreground destination tab when <see cref="RequiresForeground"/> is true.</summary>
    public string? TargetTab { get; init; }

    /// <summary>Gets the foreground destination item, card, or board id when <see cref="RequiresForeground"/> is true.</summary>
    public string? TargetId { get; init; }

    /// <summary>Gets up to 5 scrubbed visual snippet items for Siri / notification cards.</summary>
    public IReadOnlyList<IntentSnippetItem>? Items { get; init; }

    /// <summary>Gets candidate names when a spoken board lookup was ambiguous.</summary>
    public IReadOnlyList<string>? Choices { get; init; }

    /// <summary>Gets a value indicating whether the caller must disambiguate among <see cref="Choices"/>.</summary>
    public bool Ambiguous { get; init; }

    /// <summary>Builds a failure envelope.</summary>
    /// <param name="code">The stable error code.</param>
    /// <param name="spoken">The spoken refusal.</param>
    /// <returns>A failure response.</returns>
    public static IntentResponse Failure(string code, string spoken) => new(Ok: false, spoken) { ErrorCode = code };

    /// <summary>Builds a foreground handoff envelope.</summary>
    /// <param name="reason">The reason code.</param>
    /// <param name="spoken">The spoken prompt.</param>
    /// <param name="tab">The target app tab.</param>
    /// <param name="targetId">The optional target record id.</param>
    /// <returns>A foreground handoff response.</returns>
    public static IntentResponse Foreground(string reason, string spoken, string tab, string? targetId = null) =>
        new(Ok: true, spoken)
        {
            RequiresForeground = true,
            ForegroundReason = reason,
            TargetTab = tab,
            TargetId = targetId,
        };
}
