using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>The diff as one flat list: groups, files, runs of lines. A flat list draws only what is in view, and it is the page's only scroller.</summary>
internal sealed class PhoneDiffViewModel : ObservableObject
{
    private readonly Action<ReviewFixSource> _pick;
    private readonly Action<IReadOnlyList<string>> _viewed;
    private List<(DiffGroupRow Head, IReadOnlyList<PhoneDiffFile> Files)> _groups = [];
    private string? _head;

    /// <summary>The diff of one pull request.</summary>
    /// <param name="pick">Told the line a person tapped.</param>
    /// <param name="viewed">Keeps the files that are marked as viewed.</param>
    internal PhoneDiffViewModel(Action<ReviewFixSource> pick, Action<IReadOnlyList<string>> viewed)
    {
        (_pick, _viewed) = (pick, viewed);
        ToggleWrap = new PhoneCommand(() => Wrap(!Wraps));
    }

    public ObservableCollection<object> Rows { get; } = [];

    /// <summary>Gets or sets what brings a row into view; the view sets it.</summary>
    internal Action<object>? BringUp { get; set; }

    /// <summary>Gets how many files there are and how many of them were viewed.</summary>
    public string Count { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets why there is no diff, or that it isn't all of it, or null.</summary>
    public string? Note { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether long lines go on in the next row instead of off the side.</summary>
    public bool Wraps { get; private set => Set(ref field, value); }

    public string WrapSpoken => "Wrap long lines, " + (Wraps ? "on" : "off");

    public PhoneCommand ToggleWrap { get; }

    private IEnumerable<PhoneDiffFile> Files => _groups.SelectMany(static g => g.Files);

    /// <summary>Shows a diff. The one that is there already stays as the person left it.</summary>
    /// <param name="diff">The diff as served.</param>
    /// <param name="head">Its commit.</param>
    /// <param name="viewed">The files that were marked in this commit.</param>
    internal void Show(ReviewDiffView diff, string head, IReadOnlyList<string> viewed)
    {
        var files = diff.Groups.Sum(static g => g.Files.Count);
        Note = diff.Capped ? diff.CappedText ?? "Not every file is here. Open it on GitHub to see all." : files == 0 ? diff.Text ?? "No files to show." : null;
        if (string.Equals(head, _head, StringComparison.Ordinal) && _groups.Sum(static g => g.Files.Count) == files)
        {
            return;
        }

        _head = head;
        var marks = viewed.ToHashSet(StringComparer.Ordinal);
        _groups = [.. diff.Groups.Select(g => (
            new DiffGroupRow(UntrustedText.Line(g.Name), g.Files.Count, !g.Folded, Arrange),
            (IReadOnlyList<PhoneDiffFile>)[.. g.Files.Select(f => new PhoneDiffFile(f, marks.Contains(f.Path), _pick, (Arrange, Marked)) { Wraps = Wraps })]))];
        Arrange();
        ShowCount();
    }

    /// <summary>Opens a file and brings it into view.</summary>
    /// <param name="path">The file.</param>
    /// <returns>Whether the diff holds it.</returns>
    internal bool Go(string path)
    {
        foreach (var (head, files) in _groups)
        {
            if (files.FirstOrDefault(f => string.Equals(f.Head.Path, path, StringComparison.Ordinal)) is { } file)
            {
                head.IsOpen = true;
                file.Head.Fold(open: true);
                BringUp?.Invoke(file.Head);
                return true;
            }
        }

        return false;
    }

    private void Wrap(bool wraps)
    {
        Wraps = wraps;
        foreach (var file in Files)
        {
            file.Wraps = wraps;
        }

        OnChanged(nameof(WrapSpoken));
    }

    private void Arrange()
    {
        List<object> rows = [];
        foreach (var (head, files) in _groups)
        {
            rows.Add(head);
            foreach (var file in head.IsOpen ? files : [])
            {
                rows.Add(file.Head);
                rows.AddRange(file.Head.IsOpen ? file.Rows : []);
            }
        }

        Patch.To(Rows, rows);
    }

    private void Marked()
    {
        _viewed([.. Files.Where(static f => f.Head.IsViewed).Select(static f => f.Head.Path)]);
        ShowCount();
    }

    private void ShowCount() =>
        Count = string.Create(CultureInfo.InvariantCulture, $"{Files.Count(static f => f.Head.IsViewed)} of {Labels.ReviewFiles(Files.Count())} viewed");
}
