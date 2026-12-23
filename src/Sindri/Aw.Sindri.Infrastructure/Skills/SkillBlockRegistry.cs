using System.Globalization;
using System.Text;
using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Infrastructure.Skills;

/// <summary>
/// The skills folder, read again when a 'block.yaml' or 'SKILL.md' in it changes (issue 5941), so a running serve checks and launches what is on disk. A manifest
/// that stops loading keeps the block it last made, with the reason among the skipped ones. A run in flight holds the manifest it started with.
/// </summary>
/// <param name="folder">The skills folder serve resolved.</param>
internal sealed class SkillBlockRegistry(string folder) : ISkillBlocks
{
    private readonly Lock _gate = new();
    private SkillBlocks _current = new([], []);
    private string? _stamp;

    /// <inheritdoc/>
    public string Folder => folder;

    /// <inheritdoc/>
    public IReadOnlyList<LoadedSkillBlock> Loaded => Current().Loaded;

    /// <inheritdoc/>
    public IReadOnlyList<SkippedSkillBlock> Skipped => Current().Skipped;

    /// <inheritdoc/>
    public SkillBlocks LoadFolder(string trialFolder) => SkillManifestLoader.Load(trialFolder);

    private SkillBlocks Current()
    {
        lock (_gate)
        {
            try
            {
                var stamp = Stamp(folder);   // why: taken before the read, so a change during it is read again next time
                if (!string.Equals(stamp, _stamp, StringComparison.Ordinal))
                {
                    _current = KeepLastGood(_current, SkillManifestLoader.Load(folder));
                    _stamp = stamp;
                }
            }
            catch (Exception e) when (_stamp is not null && e is IOException or UnauthorizedAccessException)
            {
                // boundary: a folder that changes while it is listed (a checkout under way) is read at the next call; what loaded before stands
            }

            return _current;
        }
    }

    // Every manifest and SKILL.md with its write time and size.
    private static string Stamp(string skillsFolder)
    {
        var stamp = new StringBuilder();
        if (Directory.Exists(skillsFolder))
        {
            foreach (var skill in Directory.EnumerateDirectories(skillsFolder).Order(StringComparer.Ordinal))
            {
                Append(stamp, new FileInfo(Path.Combine(skill, "block.yaml")));
                Append(stamp, new FileInfo(Path.Combine(skill, "SKILL.md")));
            }
        }

        return stamp.ToString();
    }

    private static void Append(StringBuilder stamp, FileInfo file)
    {
        if (file.Exists)
        {
            _ = stamp.Append(CultureInfo.InvariantCulture, $"{file.FullName}|{file.LastWriteTimeUtc.Ticks}|{file.Length}\n");
        }
    }

    private static SkillBlocks KeepLastGood(SkillBlocks before, SkillBlocks read)
    {
        var broken = read.Skipped.Select(static s => s.Path).ToHashSet(StringComparer.Ordinal);
        var names = read.Loaded.Select(static b => b.Manifest.Name).ToHashSet(StringComparer.Ordinal);
        var kept = before.Loaded.Where(b => broken.Contains(b.Path) && !names.Contains(b.Manifest.Name)).ToList();
        return kept.Count == 0 ? read : new SkillBlocks([.. read.Loaded.Concat(kept).OrderBy(static b => b.Manifest.Name, StringComparer.Ordinal)], read.Skipped);
    }
}
