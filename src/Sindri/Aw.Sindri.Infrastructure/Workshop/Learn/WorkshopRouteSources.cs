namespace Aw.Sindri.Infrastructure.Workshop.Learn;

/// <summary>Static pages only. Every path segment comes from a simple file name, never a URL or code from the checkout.</summary>
internal static class WorkshopRouteSources
{
    private static readonly string[] _roots = ["app", "pages", "src/app", "src/pages"];
    private static readonly string[] _extensions = [".js", ".jsx", ".ts", ".tsx"];

    internal static IEnumerable<(string Path, string[] Files)> Discover(RepoFolder repo, string? directory)
    {
        var left = 256;
        foreach (var root in _roots)
        {
            var app = root.EndsWith("app", StringComparison.Ordinal);
            var folders = new Queue<(string Folder, string Path, string[] Layouts)>();
            folders.Enqueue((RepoFolder.Under(directory ?? string.Empty, root), string.Empty, []));
            while (folders.TryDequeue(out var at) && left-- > 0)
            {
                var files = repo.Files(at.Folder).Where(static f => _extensions.Contains(Path.GetExtension(f), StringComparer.Ordinal)).ToList();
                var layout = app ? "layout" : "_app";
                var layouts = at.Layouts.Concat(files.Where(f => string.Equals(Path.GetFileNameWithoutExtension(f), layout, StringComparison.Ordinal))
                    .Select(f => RepoFolder.Under(at.Folder, f))).ToArray();
                foreach (var file in files)
                {
                    if (Route(app, at.Path, Path.GetFileNameWithoutExtension(file)) is { } path)
                    {
                        yield return (path, [.. layouts, RepoFolder.Under(at.Folder, file)]);
                    }
                }

                foreach (var child in repo.Folders(at.Folder).Where(Segment).Take(Math.Max(0, left - folders.Count)))
                {
                    if (Include(app, at.Path, child))
                    {
                        folders.Enqueue((RepoFolder.Under(at.Folder, child), at.Path + "/" + child, layouts));
                    }
                }
            }
        }
    }

    private static bool Include(bool app, string parent, string child) =>
        parent.Length < 400 && (app || parent.Length != 0 || !string.Equals(child, "api", StringComparison.Ordinal));

    private static string? Route(bool app, string parent, string name)
    {
        if (string.Equals(name, app ? "page" : "index", StringComparison.Ordinal))
        {
            return parent.Length == 0 ? "/" : parent;
        }

        return !app && Segment(name) ? parent + "/" + name : null;
    }

    private static bool Segment(string name) => name.Length is > 0 and <= 80 && char.IsAsciiLetterOrDigit(name[0]) && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
