using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One board in the left sidebar and compact board picker.</summary>
/// <param name="id">The board's id.</param>
internal sealed class BoardChoice(string id) : ObservableObject
{
    /// <summary>The board's id.</summary>
    public string Id { get; } = id;

    /// <summary>The board's name, cleaned; with its repo when another board has the same name.</summary>
    public string Name { get; set { if (!string.Equals(field, value, StringComparison.Ordinal)) { Set(ref field, value); OnChanged(nameof(DisplayName)); OnChanged(nameof(AccessibleName)); } } } = string.Empty;

    /// <summary>The board's optional icon, cleaned; empty when none is set.</summary>
    public string Icon { get; set { if (!string.Equals(field, value, StringComparison.Ordinal)) { Set(ref field, value); OnChanged(nameof(DisplayName)); } } } = string.Empty;

    /// <summary>The icon and name together, or just the name when no icon is set.</summary>
    public string DisplayName => Icon.Length > 0 ? $"{Icon} {Name}" : Name;

    /// <summary>The board's GitHub repo, or empty for a local board.</summary>
    public string Repo { get; set => Set(ref field, value); } = string.Empty;

    /// <summary>Whether this board is the currently active board.</summary>
    public bool IsSelected { get; set => Set(ref field, value); }

    /// <summary>Total cards on this board (known for the active board).</summary>
    public int? CardCount
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(HasCardCount));
            OnChanged(nameof(CardCountText));
            OnChanged(nameof(AccessibleName));
        }
    }

    /// <summary>Cards needing attention on this board (known for the active board).</summary>
    public int NeedsYouCount
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(HasNeedsYou));
            OnChanged(nameof(NeedsYouText));
            OnChanged(nameof(AccessibleName));
        }
    }

    /// <summary>True when a card count is known.</summary>
    public bool HasCardCount => CardCount.HasValue;

    /// <summary>Formatted card count for the sidebar badge.</summary>
    public string CardCountText => CardCount is { } n ? n.ToString(CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>True when the amber Needs-you badge should show.</summary>
    public bool HasNeedsYou => NeedsYouCount > 0;

    /// <summary>Formatted amber Needs-you count.</summary>
    public string NeedsYouText => NeedsYouCount.ToString(CultureInfo.InvariantCulture);

    /// <summary>Accessible name for the sidebar row.</summary>
    public string AccessibleName =>
        HasNeedsYou ? string.Create(CultureInfo.InvariantCulture, $"{Name}, {NeedsYouCount} needs you") : Name;
}
