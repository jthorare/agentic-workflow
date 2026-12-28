namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One row of the Files pane's folder tree (#5525 R2): a folder with its fold and a Viewed box that marks every file under it, or a file with its own Viewed box.</summary>
internal sealed class ReviewTreeRowViewModel : ObservableObject
{
    private const double IndentStep = 12;
    private readonly ReviewFileTreeViewModel _tree;

    internal ReviewTreeRowViewModel(ReviewFileTreeNode node, int depth, ReviewFileTreeViewModel tree)
    {
        (Node, Depth, _tree) = (node, depth, tree);
        Refresh(viewed: 0);
    }

    /// <summary>The node the row shows.</summary>
    internal ReviewFileTreeNode Node { get; }

    /// <summary>How deep the row sits; the top level is 0.</summary>
    internal int Depth { get; }

    /// <summary>What the row shows.</summary>
    public string Name => Node.Name;

    /// <summary>The file's or folder's path.</summary>
    public string Path => Node.Path;

    /// <summary>True for a folder.</summary>
    public bool IsFolder => Node.IsFolder;

    /// <summary>True for a file.</summary>
    public bool IsFile => !Node.IsFolder;

    /// <summary>The space left of the row, by depth.</summary>
    public double IndentWidth => Depth * IndentStep;

    /// <summary>True while the folder shows what it holds.</summary>
    public bool IsExpanded
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            OnChanged(nameof(IsExpanded));
            OnChanged(nameof(FoldGlyph));
            Refresh(ViewedFiles);
            _tree.Rebuild();
        }
    } = true;

    /// <summary>"▾" open, "▸" folded; empty for a file.</summary>
    public string FoldGlyph => IsFile ? string.Empty : IsExpanded ? Labels.FoldOpen : Labels.FoldFolded;

    /// <summary>True when every file under the row is Viewed. Setting it marks every one of them Viewed, or clears them all.</summary>
    public bool IsViewed
    {
        get => Total > 0 && ViewedFiles == Total;
        set => _tree.SetViewed(this, value);
    }

    /// <summary>How many files under the row are Viewed.</summary>
    public int ViewedFiles { get; private set; }

    /// <summary>How many files are under the row.</summary>
    public int Total => Node.Files.Count;

    /// <summary>"2/5" while some, not all, of a folder's files are Viewed; empty otherwise.</summary>
    public string ViewedCount { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The screen-reader name.</summary>
    public string AutomationName { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The Viewed box's screen-reader name.</summary>
    public string ViewedName => Labels.ReviewViewedFileName(Node.Path);

    /// <summary>Shows how many of the files under the row are Viewed.</summary>
    /// <param name="viewed">That many.</param>
    internal void Refresh(int viewed)
    {
        ViewedFiles = viewed;
        ViewedCount = Labels.ReviewTreeViewedCount(viewed, Total);
        AutomationName = Labels.ReviewTreeRowName(Node.Path, Node.IsFolder, IsExpanded, viewed, Total);
        OnChanged(nameof(IsViewed));
        OnChanged(nameof(ViewedFiles));
    }
}
