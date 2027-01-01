using System.Globalization;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

#pragma warning disable MA0048 // why: these are the kinds of row of one list, and none means anything alone
namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>A group of files, such as the lockfiles. Served folded when nobody needs to read it.</summary>
internal sealed class DiffGroupRow : ObservableObject
{
    private readonly string _name;
    private readonly int _count;

    internal DiffGroupRow(string name, int count, bool isOpen, Action changed)
    {
        (_name, _count, IsOpen) = (name, count, isOpen);
        Toggle = new PhoneCommand(() =>
        {
            IsOpen = !IsOpen;
            changed();
        });
    }

    public string Text => Labels.ReviewGroupOpen(_name, _count);

    public string Spoken => IsOpen ? Text : Labels.ReviewGroupFolded(_name, _count);

    public bool IsOpen
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(Spoken));
        }
    }

    public PhoneCommand Toggle { get; }
}

/// <summary>The name of one file, with what folds it and what marks it as viewed.</summary>
internal sealed class DiffFileRow : ObservableObject
{
    private readonly Action _changed;
    private readonly Action _marked;

    internal DiffFileRow(string path, string detail, bool isViewed, Action changed, Action marked)
    {
        (Path, Detail, IsViewed, IsOpen, _changed, _marked) = (path, detail, isViewed, !isViewed, changed, marked);
        Toggle = new PhoneCommand(() => Fold(!IsOpen));
        Mark = new PhoneCommand(MarkViewed);
    }

    public string Path { get; }

    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>Gets the folder and the count of changed lines.</summary>
    public string Detail { get; }

    public bool IsOpen
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(Spoken));
        }
    }

    public bool IsViewed
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(MarkSpoken));
        }
    }

    public string Spoken => $"{Path}, {Detail}, {(IsOpen ? "open" : "folded")}";

    public string MarkSpoken => $"Viewed {Name}, {(IsViewed ? "on" : "off")}";

    public PhoneCommand Toggle { get; }

    public PhoneCommand Mark { get; }

    internal void Fold(bool open)
    {
        IsOpen = open;
        _changed();
    }

    // A file that was read folds away, and one that is to be read again opens.
    private void MarkViewed()
    {
        IsViewed = !IsViewed;
        _marked();
        Fold(!IsViewed);
    }
}

/// <summary>Why a file shows no lines.</summary>
/// <param name="Text">The words.</param>
internal sealed record DiffNoteRow(string Text);

/// <summary>The head of one run of changed lines. A tap comments on it: the way in for a person who can't tap a line.</summary>
/// <param name="Text">"Lines 40 to 48".</param>
/// <param name="Comment">Opens the sheet on its first changed line.</param>
internal sealed record DiffHunkRow(string Text, PhoneCommand Comment)
{
    public string Spoken => $"{Text}, comment or send a fix task";
}

/// <summary>Some lines that scroll sideways together. Blocks are short, so a long file draws only the ones in view.</summary>
internal sealed class DiffBlockRow(IReadOnlyList<ReviewDiffLineViewModel> lines, int from, Action<int> pick, bool wraps) : ObservableObject
{
    internal const int Most = 40;

    public IReadOnlyList<ReviewDiffLineViewModel> Lines { get; } = lines;

    public bool Wraps { get; internal set => Set(ref field, value); } = wraps;

    internal void Pick(ReviewDiffLineViewModel line)
    {
        for (var i = 0; i < Lines.Count; i++)
        {
            if (ReferenceEquals(Lines[i], line))
            {
                pick(from + i);
            }
        }
    }
}

/// <summary>What shows more lines of a long file.</summary>
internal sealed class DiffMoreRow(int left, int next, PhoneCommand show)
{
    public string Text { get; } = string.Create(CultureInfo.InvariantCulture, $"Show {Math.Min(next, left)} more of {left} lines");

    public PhoneCommand Show { get; } = show;
}
