namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>Builds the Files pane's folder tree from the changed paths (#5525 R2): folders first, each A to Z, and a folder that holds only one folder runs together with it.</summary>
internal static class ReviewFileTree
{
    /// <summary>The top-level nodes of the tree.</summary>
    /// <param name="paths">The changed files' paths ("/" between folders).</param>
    /// <returns>The nodes.</returns>
    internal static IReadOnlyList<ReviewFileTreeNode> Build(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var root = new Folder(string.Empty);
        foreach (var path in paths)
        {
            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                continue;
            }

            var at = root;
            for (var i = 0; i < parts.Length - 1; i++)
            {
                at = at.Child(parts[i]);
            }

            at.Add(parts[^1], string.Join('/', parts));
        }

        return Nodes(root);
    }

    private static List<ReviewFileTreeNode> Nodes(Folder folder)
    {
        var nodes = new List<ReviewFileTreeNode>();
        foreach (var child in folder.Folders.Values.OrderBy(static f => f.Name, StringComparer.OrdinalIgnoreCase).ThenBy(static f => f.Name, StringComparer.Ordinal))
        {
            // a folder that holds only one folder and no file runs together with it
            var run = child;
            var name = child.Name;
            while (run.Files.Count == 0 && run.Folders.Count == 1)
            {
                run = run.Folders.Values.First();
                name += "/" + run.Name;
            }

            var kids = Nodes(run);
            nodes.Add(new ReviewFileTreeNode(name, run.Path, IsFolder: true, kids, [.. kids.SelectMany(static k => k.Files)]));
        }

        foreach (var (name, path) in folder.Files.OrderBy(static f => f.Key, StringComparer.OrdinalIgnoreCase).ThenBy(static f => f.Key, StringComparer.Ordinal))
        {
            nodes.Add(new ReviewFileTreeNode(name, path, IsFolder: false, [], [path]));
        }

        return nodes;
    }

    private sealed class Folder
    {
        internal Folder(string path)
        {
            Path = path;
        }

        internal string Name => Path.Length == 0 ? string.Empty : Path[(Path.LastIndexOf('/') + 1)..];

        internal string Path { get; }

        internal Dictionary<string, Folder> Folders { get; } = new(StringComparer.Ordinal);

        internal Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);

        internal Folder Child(string name)
        {
            if (!Folders.TryGetValue(name, out var child))
            {
                child = new Folder(Path.Length == 0 ? name : Path + "/" + name);
                Folders[name] = child;
            }

            return child;
        }

        internal void Add(string name, string filePath) => Files[name] = filePath;
    }
}
