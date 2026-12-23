using System.Globalization;
using System.Text;
using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Infrastructure.Skills;

/// <summary>
/// The skills folder, read again when a 'block.yaml' or 'SKILL.md' in it changes (issue 5941), so a running serve checks and launches what is on disk. A manifest
/// that stops loading, or is gone while its skill's folder stays (git unlinks a file before it writes it), keeps the block it last made, with the reason among the skipped ones.
/// A run in flight holds the manifest it started with.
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
                _ = stamp.Append(skill).Append('\n');   // why: a folder that goes after its manifest did is a change too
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
        var kept = before.Loaded.Where(b => (broken.Contains(b.Path) || Missing(b.Path)) && !names.Contains(b.Manifest.Name)).ToList();
        if (kept.Count == 0)
        {
            return read;
        }

        var missing = kept.Where(static b => Missing(b.Path)).DistinctBy(static b => b.Path, StringComparer.Ordinal)
            .Select(static b => new SkippedSkillBlock(b.Skill, b.Path, "its block.yaml is missing"));
        return new SkillBlocks(
            [.. read.Loaded.Concat(kept).OrderBy(static b => b.Manifest.Name, StringComparer.Ordinal)],
            [.. read.Skipped, .. missing]);
    }

    // The manifest is gone and its skill's folder is not: a write under way, or a block taken out of a skill that stays (dropped at the next start).
    private static bool Missing(string manifest) => !File.Exists(manifest) && Directory.Exists(Path.GetDirectoryName(manifest));
}
