using System.Collections.ObjectModel;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <content>Which pull requests the list holds, and under which headings.</content>
internal sealed partial class ReviewsViewModel
{
    private readonly PhoneCommand _turnWaiting;
    private readonly PhoneCommand _turnYours;
    private readonly Dictionary<string, ReviewHeading> _headings = new(StringComparer.Ordinal);
    private Dictionary<string, PhoneCommand> _narrows = new(StringComparer.Ordinal);
    private bool _isYours;
    private string? _repo;
    private (string Repo, int Number)? _visitor;

    /// <summary>Gets the headings and the pull requests under them, in one list, so that a fold of the phone finds its place in it.</summary>
    public ObservableCollection<object> Lines { get; } = [];

    public IReadOnlyList<PhoneChoice> Queues { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets the repos to narrow the list to, when there is more than one.</summary>
    public IReadOnlyList<PhoneChoice> Repos { get; private set => Set(ref field, value); } = [];

    public string? Empty { get; private set => Set(ref field, value); }

    public string? EmptyHint { get; private set => Set(ref field, value); }

    internal void Turn(bool yours)
    {
        if (yours != _isYours)
        {
            (_isYours, _repo, _visitor) = (yours, null, null);
            Panes.Forget();
            Show();
        }
    }

    private static bool Is(ReviewRowView row, string id) => string.Equals(ReviewWords.Ref(row.Repo, row.Number), id, StringComparison.Ordinal);

    private IEnumerable<ReviewSectionView> Sections(bool yours) => (_list?.Groups ?? [])
        .Where(g => string.Equals(g.Kind, yours ? "yours" : "waiting", StringComparison.Ordinal))
        .SelectMany(static g => g.Sections);

    private IEnumerable<ReviewRowView> Rows(bool yours) => Sections(yours)
        .SelectMany(static s => s.Rows)
        .DistinctBy(static r => ReviewWords.Ref(r.Repo, r.Number), StringComparer.Ordinal);

    private void Narrow(string? repo)
    {
        (_repo, _visitor) = (repo, null);
        Panes.Forget();
        Show();
    }

    private void Show()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        List<object> lines = [];
        _shown.Clear();
        var sections = Sections(_isYours).ToList();
        if (!sections.SelectMany(static s => s.Rows).Any(r => string.Equals(r.Repo, _repo, StringComparison.Ordinal)))
        {
            // why: the last pull request of the chosen repo went, and its button with it, so the list must not stay narrowed to nothing
            _repo = null;
        }

        AddVisitor(sections, lines, seen);
        foreach (var section in sections)
        {
            // why: a pull request that belongs to two projects is one row, or a tap on either would light both
            var rows = section.Rows
                .Where(r => (_repo is null || string.Equals(r.Repo, _repo, StringComparison.Ordinal)) && seen.Add(ReviewWords.Ref(r.Repo, r.Number)))
                .ToList();
            if (rows.Count > 0 && (sections.Count > 1 || lines.Count > 0))
            {
                lines.Add(Heading(UntrustedText.Line(section.Name)));
            }

            lines.AddRange(rows.Select(RowOf));
        }

        Patch.To(Lines, lines);
        Panes.Update();
        MarkPicked();
        ShowChoices();
        ShowEmpty();
    }

    // One that came from another tab and isn't in the list stands on top of it, until a person looks at something else.
    private void AddVisitor(List<ReviewSectionView> sections, List<object> lines, HashSet<string> seen)
    {
        if (_visitor is { } pull && !sections.SelectMany(static s => s.Rows).Any(r => Is(r, ReviewWords.Ref(pull.Repo, pull.Number))))
        {
            _ = seen.Add(ReviewWords.Ref(pull.Repo, pull.Number));
            lines.Add(Heading("Opened from another tab"));
            var detail = DetailOf(pull.Repo, pull.Number);
            _shown.Add(detail);
            lines.Add(detail.Row);
        }
    }

    private ReviewHeading Heading(string text)
    {
        if (!_headings.TryGetValue(text, out var heading))
        {
            _headings[text] = heading = new ReviewHeading(text);
        }

        return heading;
    }

    private PhoneReviewRow RowOf(ReviewRowView row)
    {
        var detail = DetailOf(row.Repo, row.Number);
        detail.Show(row, _isYours);
        _shown.Add(detail);
        return detail.Row;
    }

    private PhoneReviewDetailViewModel DetailOf(string repo, int number)
    {
        var id = ReviewWords.Ref(repo, number);
        if (!_known.TryGetValue(id, out var detail))
        {
            var open = new PhoneCommand(() => Panes.Pick(id));
            _known[id] = detail = new PhoneReviewDetailViewModel(_context, (repo, number), _store, (open, sheet => Sheet = sheet));
        }

        return detail;
    }

    private void MarkPicked()
    {
        foreach (var detail in _shown)
        {
            detail.Row.IsOn = Panes.IsSplit && ReferenceEquals(detail, Panes.Picked);
        }
    }

    private void ShowChoices()
    {
        PhoneChoice[] queues =
        [
            new(ReviewWords.Count(ReviewWords.Waiting, Rows(yours: false).Count()), !_isYours, _turnWaiting),
            new(ReviewWords.Count(ReviewWords.Yours, Rows(yours: true).Count()), _isYours, _turnYours),
        ];
        // why: new choices are new buttons, and one replaced between a finger's press and its lift loses the tap
        Queues = queues.SequenceEqual(Queues) ? Queues : queues;
        var repos = Rows(_isYours).Select(static r => r.Repo).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        string[] choices = repos.Count < 2 ? [] : [string.Empty, .. repos];
        if (!choices.SequenceEqual(_narrows.Keys, StringComparer.Ordinal))
        {
            _narrows = choices.ToDictionary(static c => c, c => new PhoneCommand(() => Narrow(c.Length == 0 ? null : c)), StringComparer.Ordinal);
        }

        // The owner is said only where it tells two repos apart: the closed phone has room for short names.
        var hasOneOwner = !repos.Select(static r => r.Split('/')[0]).Distinct(StringComparer.Ordinal).Skip(1).Any();
        PhoneChoice[] now = [.. _narrows.Select(n => new PhoneChoice(
            Word(n.Key, hasOneOwner),
            string.Equals(n.Key, _repo ?? string.Empty, StringComparison.Ordinal),
            n.Value))];
        Repos = now.SequenceEqual(Repos) ? Repos : now;
    }

    private static string Word(string repo, bool isShort) =>
        repo.Length == 0 ? "All repos" : isShort ? repo[(repo.IndexOf('/', StringComparison.Ordinal) + 1)..] : repo;

    private void ShowEmpty()
    {
        if (_list is not { } list || AsksLogin || Lines.Count > 0)
        {
            (Empty, EmptyHint) = (null, null);
            return;
        }

        (Empty, EmptyHint) = list.Connect is { } connect
            ? ("GitHub isn't connected", UntrustedText.Line(connect.Text) + " Connect it in Sindri on the computer.")
            : Rows(!_isYours).Any() ? (_isYours ? Labels.ReviewsBoardMineEmpty : Labels.ReviewsBoardNeedsEmpty, null)
            : list.Empty is { } served ? (UntrustedText.Line(served.Text), UntrustedText.Line(served.Hint))
            : ("No open pull requests", null);
    }
}
