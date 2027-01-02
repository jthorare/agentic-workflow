using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>One file of the diff: its rows are made when it opens, and a long one shows 200 lines at a time.</summary>
internal sealed class PhoneDiffFile
{
    internal const int Window = 200;

    private readonly ReviewDiffFileView _file;
    private readonly Action<ReviewFixSource> _pick;
    private readonly Action _changed;
    private List<ReviewDiffHunkViewModel>? _hunks;
    private List<ReviewDiffLineViewModel> _lines = [];
    private List<object>? _rows;
    private int _shown = Window;

    internal PhoneDiffFile(ReviewDiffFileView file, bool isViewed, Action<ReviewFixSource> pick, (Action Changed, Action Marked) told)
    {
        (_file, _pick, _changed) = (file, pick, told.Changed);
        Head = new DiffFileRow(file.Path, DetailOf(file), isViewed, told.Changed, told.Marked);
    }

    internal DiffFileRow Head { get; }

    internal bool Wraps
    {
        get;
        set
        {
            field = value;
            foreach (var block in (_rows ?? []).OfType<DiffBlockRow>())
            {
                block.Wraps = value;
            }
        }
    }

    internal IReadOnlyList<object> Rows => _rows ??= Make();

    private static string DetailOf(ReviewDiffFileView file)
    {
        string[] parts =
        [
            UntrustedText.Line(Path.GetDirectoryName(file.Path) ?? string.Empty),
            string.Equals(file.Status, "modified", StringComparison.Ordinal) ? string.Empty : file.Status,
            file.PreviousPath is { Length: > 0 } was ? "was " + UntrustedText.Line(was) : string.Empty,
            Labels.ReviewStat(file.Additions, file.Deletions),
        ];
        return string.Join(" · ", parts.Where(static p => p.Length > 0));
    }

    private List<object> Make()
    {
        if (_hunks is null)
        {
            _hunks = _file.Patch is { Length: > 0 } patch ? ReviewPatch.Hunks(patch, _file.Path) : [];
            _lines = [.. _hunks.SelectMany(static h => h.Lines)];
        }

        List<object> rows = [];
        if ((_file.Omitted ?? _file.Note) is { Length: > 0 } why)
        {
            rows.Add(new DiffNoteRow(UntrustedText.Block(why)));
        }
        else if (_lines.Count == 0)
        {
            rows.Add(new DiffNoteRow("No lines to show: the file is binary or empty, or only its name or mode changed."));
        }

        AddHunks(rows);
        if (_lines.Count > _shown)
        {
            rows.Add(new DiffMoreRow(_lines.Count - _shown, Window, new PhoneCommand(More)));
        }

        return rows;
    }

    private void AddHunks(List<object> rows)
    {
        var at = 0;
        foreach (var hunk in _hunks ?? [])
        {
            if (at >= _shown)
            {
                return;
            }

            var first = at;
            rows.Add(new DiffHunkRow(Capital(hunk.AutomationName), new PhoneCommand(() => Pick(first + FirstChange(hunk)))));
            foreach (var lines in hunk.Lines.Take(_shown - at).Chunk(DiffBlockRow.Most))
            {
                rows.Add(new DiffBlockRow(lines, at, Pick, Wraps));
                at += lines.Length;
            }
        }
    }

    // why: the rows before the button stay the same objects, so the page doesn't jump under the finger that asked for more
    private void More()
    {
        var old = _rows ?? [];
        _shown += Window;
        var next = Make();
        var same = old.Count - 1;
        if (same > 0 && old[same - 1] is DiffBlockRow last && next[same - 1] is DiffBlockRow now && now.Lines.Count != last.Lines.Count)
        {
            same--;
        }

        _rows = [.. old.Take(same), .. next.Skip(same)];
        _changed();
    }

    private void Pick(int line)
    {
        if (_lines.Count > 0)
        {
            _pick(new ReviewFixSource("line", _file.Path, string.Empty) { Lines = _lines, At = Math.Clamp(line, 0, _lines.Count - 1) });
        }
    }

    private static int FirstChange(ReviewDiffHunkViewModel hunk)
    {
        for (var i = 0; i < hunk.Lines.Count; i++)
        {
            if (hunk.Lines[i].IsAdded || hunk.Lines[i].IsRemoved)
            {
                return i;
            }
        }

        return 0;
    }

    private static string Capital(string words) => words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];
}
