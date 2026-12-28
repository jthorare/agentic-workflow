namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One live agent session in the Board left sidebar under LIVE AGENTS (REX).</summary>
/// <param name="cardId">The card id this session is bound to.</param>
internal sealed class BoardAgentEntry(string cardId) : ObservableObject
{
    /// <summary>The bound card id.</summary>
    public string CardId { get; } = cardId;

    /// <summary>Short headline (issue key or card title).</summary>
    public string Headline
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(AccessibleName));
        }
    } = string.Empty;

    /// <summary>Secondary status line (e.g. "Waiting · Open Rex" or "Running · blk_42").</summary>
    public string StatusText
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(AccessibleName));
        }
    } = string.Empty;

    /// <summary>The Rex block id, if any.</summary>
    public string? RexBlock { get; set => Set(ref field, value); }

    /// <summary>True when the session is actively working (blue accent).</summary>
    public bool IsRunning { get; set => Set(ref field, value); }

    /// <summary>True when the session needs the owner (amber accent).</summary>
    public bool IsWaiting { get; set => Set(ref field, value); }

    /// <summary>True when the card's checks or session failed (red accent).</summary>
    public bool IsFailed { get; set => Set(ref field, value); }

    /// <summary>True while the panel on the right shows this agent's card.</summary>
    public bool IsSelected
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(AccessibleName));
        }
    }

    /// <summary>Accessible name for screen readers and UI automation.</summary>
    public string AccessibleName => (string.IsNullOrEmpty(StatusText) ? Headline : Headline + ", " + StatusText) + (IsSelected ? ", " + Labels.BoardAgentOpen : string.Empty);
}
