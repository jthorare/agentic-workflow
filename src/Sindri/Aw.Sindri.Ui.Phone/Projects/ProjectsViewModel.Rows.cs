using System.Collections.ObjectModel;
using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <content>Which projects the list holds, in which order and under which headings.</content>
internal sealed partial class ProjectsViewModel
{
    private const string Finished = "fold:finished";
    private const string Hidden = "fold:hidden";

    private readonly Dictionary<ProjectView, PhoneCommand> _turns;
    private readonly Dictionary<PhoneProjectSort, PhoneCommand> _sorts;
    private readonly Dictionary<ProjectGrouping, PhoneCommand> _groups;
    private readonly Dictionary<string, ProjectHeading> _headings = new(StringComparer.Ordinal);
    private readonly HashSet<string> _open = new(StringComparer.Ordinal);
    private PhoneProjectSort _sort = PhoneProjectSort.Updated;
    private ProjectGrouping _grouping = ProjectGrouping.State;

    /// <summary>Gets the headings and the projects under them, in one list, so that a fold of the phone finds its place in it.</summary>
    public ObservableCollection<object> Lines { get; } = [];

    /// <summary>Gets or sets the words the list is narrowed to.</summary>
    public string Search
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            Triage.Search(field.Trim());
            Show(byPerson: true);
        }
    } = string.Empty;

    public bool ShowsOptions { get; private set => Set(ref field, value); }

    public string OptionsLabel => "Sort: " + ProjectWords.Of(_sort);

    public string OptionsName => $"Sort by {ProjectWords.Of(_sort)}, group by {ProjectWords.Of(_grouping)}";

    public IReadOnlyList<PhoneChoice> Sorts => [.. _sorts.Select(s => new PhoneChoice(ProjectWords.Of(s.Key), s.Key == _sort, s.Value))];

    public IReadOnlyList<PhoneChoice> Groups => [.. _groups.Select(g => new PhoneChoice(ProjectWords.Of(g.Key), g.Key == _grouping, g.Value))];

    public PhoneCommand ToggleOptions { get; }

    public PhoneCommand ClearSearch { get; }

    private void Arrange(PhoneProjectSort sort, ProjectGrouping grouping)
    {
        (_sort, _grouping) = (sort, grouping);
        foreach (var name in (string[])[nameof(OptionsLabel), nameof(OptionsName), nameof(Sorts), nameof(Groups)])
        {
            OnChanged(name);
        }

        Show();
    }

    private IEnumerable<ProjectCardView> InView() => _list?.Projects.Where(c => ProjectRows.InView(_view, c)) ?? [];

    private void Show(bool byPerson = false)
    {
        var picked = Panes.Picked?.Id;
        var lines = new List<object>();
        _shown.Clear();
        if (_list is { } list && !IsTriage)
        {
            Missing = ProjectRows.FactsMissing(list) ? Labels.ProjectSindriFactsMissing + "." : null;
            AddGroups(list, lines);
            if (_view == ProjectView.All)
            {
                AddFold(Finished, Labels.ProjectsFinishedTitle, list.Finished, hidden: false, lines);
                AddFold(Hidden, Labels.ProjectsHiddenTitle, list.Hidden, hidden: true, lines);
            }
        }

        // why: a search that leaves the picked project out is the person's own doing, so the first match takes its place and nothing says that it went
        if (byPerson && !_shown.Exists(s => string.Equals(s.Id, picked, StringComparison.Ordinal)))
        {
            Panes.Forget();
        }

        Patch.To(Lines, lines);
        Panes.Update();
        MarkPicked();
        ShowViews();
        ShowEmpty();
        PlaceProblem();
    }

    private void AddGroups(ProjectList list, List<object> lines)
    {
        foreach (var group in ProjectRows.Grouped(Sorted(InView().Where(Matches)), _grouping, ProjectRows.FactsMissing(list)))
        {
            if (group.Heading.Length > 0)
            {
                lines.Add(Heading("group:" + group.Heading, ProjectWords.Count(group.Heading, group.Cards.Count), isOpen: true));
            }

            lines.AddRange(group.Cards.Select(c => RowOf(c, hidden: false)));
        }
    }

    // A search looks into the folds too, and opens one that holds a match.
    private void AddFold(string id, string title, IReadOnlyList<ProjectCardView> cards, bool hidden, List<object> lines)
    {
        var found = Sorted(cards.Where(Matches));
        if (found.Count == 0)
        {
            return;
        }

        var isOpen = _open.Contains(id) || Search.Trim().Length > 0;
        lines.Add(Heading(id, ProjectWords.Count(title, found.Count), isOpen));
        if (isOpen)
        {
            lines.AddRange(found.Select(c => RowOf(c, hidden)));
        }
    }

    private ProjectHeading Heading(string id, string text, bool isOpen)
    {
        if (!_headings.TryGetValue(id, out var heading))
        {
            _headings[id] = heading = new ProjectHeading(id, id.StartsWith("fold:", StringComparison.Ordinal) ? new PhoneCommand(() => Fold(id)) : null);
        }

        heading.Show(text, isOpen);
        return heading;
    }

    private void Fold(string id)
    {
        if (!_open.Remove(id))
        {
            _ = _open.Add(id);
        }

        Show(byPerson: true);
    }

    private PhoneProjectRow RowOf(ProjectCardView card, bool hidden)
    {
        if (!_known.TryGetValue(card.Id, out var sheet))
        {
            var id = card.Id;
            _known[id] = sheet = new PhoneProjectSheetViewModel(_context, card, new PhoneCommand(() => Panes.Pick(id)), ReadAgain);
        }

        sheet.Show(card, hidden, _context.Clock.GetLocalNow());
        _shown.Add(sheet);
        return sheet.Row;
    }

    private IReadOnlyList<ProjectCardView> Sorted(IEnumerable<ProjectCardView> cards) => _sort switch
    {
        PhoneProjectSort.Target => ProjectRows.Sorted(cards, ProjectSort.Target),
        PhoneProjectSort.Name => ProjectRows.Sorted(cards, ProjectSort.Name),
        PhoneProjectSort.Progress => [.. ProjectRows.Sorted(cards, ProjectSort.Name).OrderByDescending(static c => ProjectWords.Progress(c) ?? -1)],
        PhoneProjectSort.Updated => ProjectRows.Sorted(cards, ProjectSort.Activity),
        _ => ProjectRows.Sorted(cards, ProjectSort.Activity),
    };

    private bool Matches(ProjectCardView card)
    {
        var search = Search.Trim();
        string?[] words = [card.Name, card.Lead?.Name, card.Notes, Labels.ProjectStateWord(card.State)];
        return search.Length == 0 || words.Any(t => t?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
    }

    private void MarkPicked()
    {
        foreach (var sheet in _shown)
        {
            sheet.Row.IsOn = Panes.IsSplit && ReferenceEquals(sheet, Panes.Picked);
        }
    }

    private void ShowEmpty()
    {
        IsNoMatch = false;
        if (_list is not { } list || IsTriage || Lines.Count > 0)
        {
            (Empty, EmptyHint) = (null, null);
            return;
        }

        if (Search.Trim() is { Length: > 0 } search && (InView().Any() || _view == ProjectView.All))
        {
            (IsNoMatch, Empty, EmptyHint) = (true, $"No project matches “{search}”", "Search looks at the name, the state, the notes and the lead.");
            return;
        }

        var (title, hint) = ProjectWords.Empty(_view);
        (Empty, EmptyHint) = (title, list is { Projects.Count: 0, Empty: { Length: > 0 } served } ? UntrustedText.Line(served) : hint);
    }
}
