using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The one skill of a column, as its header and the flyout under it show it.</summary>
internal sealed class ColumnSkillViewModel(BoardColumnViewModel column) : ObservableObject
{
    private static readonly string[] _inputs = ["none", "pull", "ticket", "branch"];

    /// <summary>The column.</summary>
    public BoardColumnViewModel Column { get; } = column;

    /// <summary>The installed skills, to choose one.</summary>
    public ObservableCollection<InstalledSkillView> Choices { get; } = [];

    /// <summary>The choice that <see cref="Chosen"/> names, for the list.</summary>
    public InstalledSkillView? Picked
    {
        get => Choices.FirstOrDefault(c => string.Equals(c.Name, Chosen, StringComparison.Ordinal));
        set => Chosen = value?.Name;
    }

    /// <summary>What can be typed after the skill's name, in the order of the server's words.</summary>
    public IReadOnlyList<string> Values { get; } = ["No value", "Pull request number", "Ticket key", "Branch"];

    /// <summary>The chosen skill.</summary>
    public string? Chosen
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(Picked));
            OnChanged(nameof(CanSave));
        }
    }

    /// <summary>The chosen value's place in <see cref="Values"/>.</summary>
    public int ValueIndex { get; set => Set(ref field, value); }

    /// <summary>The server's word for the chosen value.</summary>
    internal string Input => _inputs[Math.Clamp(ValueIndex, 0, _inputs.Length - 1)];

    /// <summary>The rule the column has, or null.</summary>
    internal BoardBindingRowView? Rule
    {
        get;
        set
        {
            field = value;
            OnChanged(nameof(Badge));
            OnChanged(nameof(HasBadge));
            OnChanged(nameof(CanRemove));
            OnChanged(nameof(SaveText));
            OnChanged(nameof(Held));
            OnChanged(nameof(HasHeld));
            OnChanged(nameof(Filtered));
            OnChanged(nameof(HasFiltered));
        }
    }

    /// <summary>'/name' for the column's header; empty with no skill.</summary>
    public string Badge => Rule?.Skills is [var first, ..] rest
        ? "/" + BoardText.Clean(first.Skill) + (rest.Count > 1 ? $" +{(rest.Count - 1).ToString(CultureInfo.InvariantCulture)}" : string.Empty) + (Rule.Paused ? " (paused)" : string.Empty)
        : string.Empty;

    /// <summary>True when the column has a skill.</summary>
    public bool HasBadge => Badge.Length > 0;

    /// <summary>What a rule this screen can't make holds, so a save never drops it unseen; else empty.</summary>
    public string Held => Rule?.Skills is { } skills && !Ours(skills)
        ? $"This column has {string.Join(", ", skills.Select(static s => "/" + BoardText.Clean(s.Skill)))}, set outside this screen. Replace puts your one skill in their place."
        : string.Empty;

    /// <summary>True when <see cref="Held"/> says something.</summary>
    public bool HasHeld => Held.Length > 0;

    /// <summary>One line when the API or MCP put a filter on the rule; a save keeps it. Else empty.</summary>
    public string Filtered => Rule?.Filter is null ? string.Empty : "This rule has a filter: only a card that passes it gets the skill.";

    /// <summary>True when <see cref="Filtered"/> says something.</summary>
    public bool HasFiltered => Filtered.Length > 0;

    /// <summary>The save button's word.</summary>
    public string SaveText => HasHeld ? "Replace" : "Save";

    /// <summary>True when a skill is chosen and no write runs.</summary>
    public bool CanSave => Chosen is not null && !Busy;

    /// <summary>True when the column has a rule to remove.</summary>
    public bool CanRemove => Rule is not null && !Busy;

    /// <summary>Why nothing can be chosen, what went wrong or what was done.</summary>
    public string Note
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(HasNote));
        }
    } = string.Empty;

    /// <summary>True when <see cref="Note"/> says something.</summary>
    public bool HasNote => Note.Length > 0;

    /// <summary>True while a write runs.</summary>
    internal bool Busy
    {
        get;
        set
        {
            field = value;
            OnChanged(nameof(CanSave));
            OnChanged(nameof(CanRemove));
        }
    }

    /// <summary>Fills the list, and picks what the column has now.</summary>
    internal void Offer(IReadOnlyList<InstalledSkillView> offered)
    {
        Patch.To(Choices, [.. offered]);
        var held = Editable();
        Chosen = held is not null && offered.Any(o => string.Equals(o.Name, held.Skill, StringComparison.Ordinal)) ? held.Skill : null;
        OnChanged(nameof(Picked));
        ValueIndex = Math.Max(0, Array.IndexOf(_inputs, held?.Input ?? _inputs[0]));
        Note = offered.Count == 0 ? "Claude Code has no installed skill to choose here." : string.Empty;
    }

    // the skill this screen can show as chosen: the rule's only one, with a value offered here
    private ColumnSkillView? Editable()
    {
        var skills = Rule?.Skills;
        return skills is { Count: 1 } && Ours(skills) ? skills[0] : null;
    }

    // one skill with a value this screen offers and no output, which a save from here would drop
    private static bool Ours(IReadOnlyList<ColumnSkillView> skills) =>
        skills is [{ Output: null } only] && _inputs.Contains(only.Input ?? _inputs[0], StringComparer.Ordinal);
}
