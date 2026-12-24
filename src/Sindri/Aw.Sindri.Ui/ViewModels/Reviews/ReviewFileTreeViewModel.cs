using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Files pane's folder tree (#5525 R2): the rows to draw, with each folder's fold and how many files under each row are Viewed. It holds no state of its own about Viewed: the files do.</summary>
internal sealed class ReviewFileTreeViewModel : ObservableObject
{
    private readonly Dictionary<string, ReviewTreeRowViewModel> _rowsByPath = new(StringComparer.Ordinal);
    private IReadOnlyList<ReviewFileTreeNode> _nodes = [];
    private IReadOnlyDictionary<string, ReviewDiffFileViewModel> _files = new Dictionary<string, ReviewDiffFileViewModel>(StringComparer.Ordinal);

    /// <summary>The rows in reading order: folders first, each folder's rows under it while it is open.</summary>
    public ObservableCollection<ReviewTreeRowViewModel> Rows { get; } = [];

    /// <summary>True when there are rows to draw.</summary>
    public bool HasRows => Rows.Count > 0;

    /// <summary>The tree's screen-reader name.</summary>
    public static string TreeName => Labels.ReviewTreeName;

    /// <summary>A folder's Viewed box was set: the diff marks that folder's files.</summary>
    internal event EventHandler<ReviewFolderViewedEventArgs>? FolderViewed;

    /// <summary>Builds the tree for these files.</summary>
    /// <param name="files">The diff's files, by path.</param>
    internal void Show(IReadOnlyDictionary<string, ReviewDiffFileViewModel> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        _files = files;
        _nodes = ReviewFileTree.Build(files.Keys);
        _rowsByPath.Clear();
        Rebuild();
    }

    /// <summary>Clears the tree while the page is read.</summary>
    internal void Clear()
    {
        _files = new Dictionary<string, ReviewDiffFileViewModel>(StringComparer.Ordinal);
        _nodes = [];
        _rowsByPath.Clear();
        Rows.Clear();
        OnChanged(nameof(HasRows));
    }

    /// <summary>Draws the rows again: after a folder folds or opens.</summary>
    internal void Rebuild()
    {
        var shown = new List<ReviewTreeRowViewModel>();
        Add(shown, _nodes, depth: 0);
        Patch.To(Rows, shown);
        OnChanged(nameof(HasRows));
    }

    /// <summary>A file's Viewed mark changed: every row counts again.</summary>
    internal void Refresh()
    {
        foreach (var row in _rowsByPath.Values)
        {
            row.Refresh(row.Node.Files.Count(p => _files.TryGetValue(p, out var file) && file.IsViewed));
        }
    }

    /// <summary>A row's Viewed box was set.</summary>
    /// <param name="row">The row.</param>
    /// <param name="viewed">True to mark its files Viewed, false to clear them.</param>
    internal void SetViewed(ReviewTreeRowViewModel row, bool viewed)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.IsFile)
        {
            if (_files.TryGetValue(row.Path, out var file))
            {
                file.IsViewed = viewed;
            }

            return;
        }

        FolderViewed?.Invoke(this, new ReviewFolderViewedEventArgs([.. row.Node.Files.Select(p => _files.GetValueOrDefault(p)).OfType<ReviewDiffFileViewModel>()], viewed));
    }

    private void Add(List<ReviewTreeRowViewModel> shown, IReadOnlyList<ReviewFileTreeNode> nodes, int depth)
    {
        foreach (var node in nodes)
        {
            if (!_rowsByPath.TryGetValue(node.Path, out var row))
            {
                row = new ReviewTreeRowViewModel(node, depth, this);
                row.Refresh(node.Files.Count(p => _files.TryGetValue(p, out var file) && file.IsViewed));
                _rowsByPath[node.Path] = row;
            }

            shown.Add(row);
            if (node.IsFolder && row.IsExpanded)
            {
                Add(shown, node.Children, depth + 1);
            }
        }
    }
}
