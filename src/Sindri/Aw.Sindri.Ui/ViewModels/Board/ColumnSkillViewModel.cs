using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The one skill of a column, as its header and the flyout under it show it.</summary>
internal sealed class ColumnSkillViewModel(BoardColumnViewModel column) : ObservableObject
{
    private static readonly string[] _inputs = ["none", "pull", "ticket", "branch"];

    // what the preview shows after the skill's name, by the value's place
    private static readonly string[] _typed = [string.Empty, " <pull request number>", " <ticket key>", " <branch>"];

    // what this computer can run, or null while that isn't known: not read, or read without the board's repository
    private IReadOnlyList<InstalledSkillView>? _known;

    /// <summary>The column.</summary>
    public BoardColumnViewModel Column { get; } = column;

    /// <summary>The installed skills, to choose one.</summary>
    public ObservableCollection<InstalledSkillView> Choices { get; } = [];

    /// <summary>The choice that <see cref="Chosen"/> names, for the list.</summary>
    public InstalledSkillView? Picked
    {
        get => Find(Choices, Chosen);

        // why: the list shows a held alias as its skill; writing that entry back must not rename what the rule holds
        set
        {
            if (value is null || !ReferenceEquals(value, Find(Choices, Chosen)))
            {
                Chosen = value?.Name;
            }
        }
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
            PreviewChanged();
        }
    }

    /// <summary>The chosen value's place in <see cref="Values"/>.</summary>
    public int ValueIndex
    {
        get;
        set
        {
            Set(ref field, value);
            PreviewChanged();
        }
    }

    /// <summary>The workflows that also run when a card enters the column.</summary>
    internal IReadOnlyList<string> Workflows
    {
        get;
        set
        {
            field = value;
            PreviewChanged();
        }
    } = [];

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
            PreviewChanged();
        }
    }

    /// <summary>'/name' for the column's header; empty with no skill.</summary>
    public string Badge => Rule?.Skills is [var first, ..] rest
        ? "/" + BoardText.Clean(first.Skill) + (rest.Count > 1 ? $" +{(rest.Count - 1).ToString(CultureInfo.InvariantCulture)}" : string.Empty)
            + (Missing(first.Skill) ? " (not installed)" : string.Empty) + (Rule.Paused ? " (paused)" : string.Empty)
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

    /// <summary>One line that says what a save does and what else runs; empty when there is nothing to say.</summary>
    public string Preview => string.Join(' ', new[] { Runs(), Replaces() }.Concat(Beside()).Append(Unpauses()).Where(static s => s is not null));

    /// <summary>True when <see cref="Preview"/> says something.</summary>
    public bool HasPreview => Preview.Length > 0;

    /// <summary>The save button's word.</summary>
    public string SaveText => HasHeld ? "Replace" : "Save";

    /// <summary>True when a skill that can run is chosen and no write runs.</summary>
    public bool CanSave => Chosen is { } chosen && !Missing(chosen) && !Busy;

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

    /// <summary>Empties the list while it is read, so nothing from before can be saved.</summary>
    internal void Reading()
    {
        Patch.To(Choices, []);
        Chosen = null;
        ValueIndex = 0;
        Note = "Loading the skills...";
    }

    /// <summary>Takes in what can run here, so that a skill that is gone shows as gone. A list without the repository's skills says nothing about that.</summary>
    internal void Know(IReadOnlyList<InstalledSkillView> listed, bool noCopy)
    {
        _known = noCopy ? null : listed;
        OnChanged(nameof(Badge));
        OnChanged(nameof(CanSave));
        PreviewChanged();
    }

    /// <summary>Fills the list, and picks what the column has now.</summary>
    internal void Offer(IReadOnlyList<InstalledSkillView> offered, string? repo, bool noCopy)
    {
        Know(offered, noCopy);
        var held = Editable();

        // why: a saved skill that is gone stays in the list and says so, instead of an empty choice
        var gone = held is not null && Find(offered, held.Skill) is null ? held.Skill : null;
        Patch.To(Choices, gone is null ? [.. offered] : [new InstalledSkillView(gone, "Not installed here."), .. offered]);
        Chosen = held?.Skill;
        OnChanged(nameof(Picked));
        ValueIndex = Math.Max(0, Array.IndexOf(_inputs, held?.Input ?? _inputs[0]));
        Note = Listed(repo, noCopy, offered.Count > 0);
    }

    // what is in the list, when that is not the person's skills with the board's repository's
    private static string Listed(string? repo, bool noCopy, bool any) => (noCopy, repo, any) switch
    {
        (true, _, true) => "This computer has no copy of the board's repository, so only your own skills are listed.",
        (true, _, false) => "This computer has no copy of the board's repository, and you have no skills of your own.",
        (false, null, true) => "This board has no repository, so only your own skills are listed.",
        (false, null, false) => "This board has no repository, and you have no skills of your own.",
        (false, _, false) => "Neither you nor this repository has a skill.",
        _ => string.Empty,
    };

    // the entry that runs under a name: by its own name first, then by one of its other names, as the server's check does
    private static InstalledSkillView? Find(IReadOnlyCollection<InstalledSkillView> list, string? name) =>
        name is null ? null
            : list.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal))
                ?? list.FirstOrDefault(c => c.Aliases?.Contains(name, StringComparer.Ordinal) == true);

    private bool Missing(string skill) => _known is not null && Find(_known, skill) is null;

    private string? Runs() => Chosen is not { } chosen ? null
        : Missing(chosen) ? $"/{BoardText.Clean(chosen)} is not installed here, so a card that enters {Column.Name} gets nothing."
        : $"When a card enters {Column.Name}, its agent runs /{BoardText.Clean(chosen)}{_typed[Math.Clamp(ValueIndex, 0, _typed.Length - 1)]}.";

    // why: a rule with more than this screen holds has its own line, in Held
    private string? Replaces() => Chosen is { } chosen && !HasHeld && Rule?.Skills is [var now] && !string.Equals(now.Skill, chosen, StringComparison.Ordinal)
        ? $"This replaces /{BoardText.Clean(now.Skill)}."
        : null;

    private IEnumerable<string> Beside() => Workflows.Select(w => Chosen is null && Rule is null
        ? $"The workflow {BoardText.Clean(w)} runs when a card enters."
        : $"The workflow {BoardText.Clean(w)} stays, so both run.");

    private string? Unpauses() => Chosen is { } chosen && !Missing(chosen) && Rule is { Paused: true } ? "This stage is paused: Save turns it on." : null;

    private void PreviewChanged()
    {
        OnChanged(nameof(Preview));
        OnChanged(nameof(HasPreview));
    }

    // the skill this screen can show as chosen: the rule's only one, with a value offered here
    private ColumnSkillView? Editable()
    {
        var skills = Rule?.Skills;
        return skills is { Count: 1 } && Ours(skills) ? skills[0] : null;
    }

    // one skill with a value this screen offers and no output or fixed arguments, which a save from here would drop
    private static bool Ours(IReadOnlyList<ColumnSkillView> skills) =>
        skills is [{ Output: null, Args: null } only] && _inputs.Contains(only.Input ?? _inputs[0], StringComparer.Ordinal);
}
