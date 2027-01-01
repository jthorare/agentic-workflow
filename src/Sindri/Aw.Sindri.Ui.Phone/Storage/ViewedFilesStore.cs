using System.Globalization;
using System.Text.Json;
using Aw.Kernel.Json;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>
/// The viewed marks of one computer, in a file beside its unsent texts: they go with the computer, and after 30 days without a change. A mark holds for one
/// commit, and the marks of the 50 commits marked last are kept.
/// </summary>
internal sealed class ViewedFilesStore
{
    internal const int Most = 50;

    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(StorageJsonContext.Default);

    private readonly string? _folder;
    private readonly List<KeptViewed> _pulls;

    /// <summary>The marks of one computer.</summary>
    /// <param name="root">The folder of all computers, or null on a phone that keeps none.</param>
    /// <param name="computer">The computer's id.</param>
    internal ViewedFilesStore(string? root, string computer)
    {
        _folder = root is null ? null : ChatFile.FolderOf(root, computer);
        _pulls = Load();
    }

    internal IReadOnlyList<string> Of(string repo, int number, string head) => _pulls.Find(p => Is(p, Key(repo, number, head)))?.Paths ?? [];

    internal void Set(string repo, int number, string head, IReadOnlyList<string> paths)
    {
        var key = Key(repo, number, head);
        _ = _pulls.RemoveAll(p => Is(p, key));
        if (paths.Count > 0)
        {
            _pulls.Insert(0, new KeptViewed(key, paths));
        }

        if (_pulls.Count > Most)
        {
            _pulls.RemoveRange(Most, _pulls.Count - Most);
        }

        Save();
    }

    private static string FileIn(string folder) => Path.Combine(folder, "viewed.json");

    private static bool Is(KeptViewed kept, string key) => string.Equals(kept.Key, key, StringComparison.Ordinal);

    private static string Key(string repo, int number, string head) => string.Create(CultureInfo.InvariantCulture, $"{repo}#{number}@{head}");

    private List<KeptViewed> Load()
    {
        try
        {
            return _folder is not null && File.Exists(FileIn(_folder))
                ? AwJson.Deserialize<KeptViews>(File.ReadAllBytes(FileIn(_folder)), _json).Match(static kept => kept.Pulls.ToList(), static _ => [])
                : [];
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            // why: marks that can't be read must not keep the page from opening
            return [];
        }
    }

    private void Save()
    {
        if (_folder is null)
        {
            return;
        }

        try
        {
            _ = Directory.CreateDirectory(_folder);
            var next = FileIn(_folder) + ".new";
            File.WriteAllBytes(next, AwJson.Serialize(new KeptViews(_pulls), _json));
            File.Move(next, FileIn(_folder), overwrite: true);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            // why: the marks are still on the screen; the next one writes them all again
        }
    }
}
