using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Infrastructure.Sandbox.Launch;

/// <summary>
/// Stages a skill's real files (resolving symlinks) into an Antigravity per-launch config folder ('&lt;loginDir&gt;/config/skills/&lt;skill&gt;'),
/// together with any skills named in its requires.yaml and any sibling '_shared' folder, so agy inside the sandbox never hits a dangling symlink or blocked host home path.
/// </summary>
internal static class AntigravitySkillStaging
{
    private const int MaxDepth = 8;

    /// <summary>Copies the skill and its required sub-skills into <paramref name="configDir"/>/skills.</summary>
    /// <param name="configDir">The staged '&lt;loginDir&gt;/config' directory.</param>
    /// <param name="skill">The skill launch.</param>
    /// <param name="ownerHome">The owner's host home directory (fallback when <see cref="SkillLaunch.ManifestPath"/> is absent).</param>
    /// <returns>True when staging succeeded (or no files exist for a synthetic launch without ManifestPath); false when the skill name is unsafe or its manifest directory is missing.</returns>
    internal static bool Stage(string configDir, SkillLaunch skill, string ownerHome)
    {
        if (!IsSafeName(skill.Skill))
        {
            return false;
        }

        var ownerSkills = Path.Combine(ownerHome, ".gemini", "config", "skills");
        if (!TryLocatePrimary(skill, ownerSkills, out var primarySource, out var parentSkills))
        {
            return skill.ManifestPath is null;
        }

        var skillsDest = Path.Combine(configDir, "skills");
        OwnerOnly.EnsureDirectory(skillsDest);
        CopyGraph(skillsDest, skill.Skill, primarySource, parentSkills, ownerSkills);
        CopyShared(skillsDest, parentSkills);
        return true;
    }

    private static bool TryLocatePrimary(SkillLaunch skill, string ownerSkills, out string source, out string? parentSkills)
    {
        if (skill.ManifestPath is { } manifest)
        {
            var dir = Path.GetDirectoryName(manifest);
            if (dir is not null && Directory.Exists(dir))
            {
                source = ResolveDirectory(dir);
                parentSkills = Path.GetDirectoryName(dir);
                return true;
            }

            source = string.Empty;
            parentSkills = null;
            return false;
        }

        var installed = Path.Combine(ownerSkills, skill.Skill);
        if (Directory.Exists(installed))
        {
            source = ResolveDirectory(installed);
            parentSkills = ownerSkills;
            return true;
        }

        source = string.Empty;
        parentSkills = null;
        return false;
    }

    private static void CopyGraph(string skillsDest, string rootSkill, string rootSource, string? parentSkills, string ownerSkills)
    {
        var queued = new HashSet<string>(StringComparer.Ordinal) { rootSkill };
        var pending = new Queue<(string Name, string Source)>();
        pending.Enqueue((rootSkill, rootSource));

        while (pending.Count > 0)
        {
            var (name, source) = pending.Dequeue();
            CopyTree(source, Path.Combine(skillsDest, name), new HashSet<string>(StringComparer.Ordinal), depth: 0);
            EnqueueRequired(source, parentSkills, ownerSkills, queued, pending);
        }
    }

    private static void EnqueueRequired(string sourceDir, string? parentSkills, string ownerSkills, HashSet<string> queued, Queue<(string Name, string Source)> pending)
    {
        var requiresPath = Path.Combine(sourceDir, "requires.yaml");
        if (!File.Exists(requiresPath))
        {
            return;
        }

        var requires = SkillRequires.Parse(File.ReadAllText(requiresPath), out var problem);
        if (problem is not null)
        {
            return;
        }

        foreach (var req in requires.Skills)
        {
            if (IsSafeName(req) && queued.Add(req) && FindSkillDir(req, parentSkills, ownerSkills) is { } found)
            {
                pending.Enqueue((req, found));
            }
        }
    }

    private static void CopyShared(string skillsDest, string? parentSkills)
    {
        if (parentSkills is null)
        {
            return;
        }

        var shared = Path.Combine(parentSkills, "_shared");
        if (Directory.Exists(shared))
        {
            CopyTree(ResolveDirectory(shared), Path.Combine(skillsDest, "_shared"), new HashSet<string>(StringComparer.Ordinal), depth: 0);
        }
    }

    private static string? FindSkillDir(string name, string? parentSkills, string ownerSkills)
    {
        if (parentSkills is not null)
        {
            var sibling = Path.Combine(parentSkills, name);
            if (Directory.Exists(sibling))
            {
                return ResolveDirectory(sibling);
            }
        }

        var installed = Path.Combine(ownerSkills, name);
        return Directory.Exists(installed) ? ResolveDirectory(installed) : null;
    }

    private static void CopyTree(string source, string destination, HashSet<string> visited, int depth)
    {
        if (depth > MaxDepth || !visited.Add(Path.GetFullPath(source)))
        {
            return;
        }

        OwnerOnly.EnsureDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            var resolved = ResolveFile(file);
            if (resolved is not null)
            {
                OwnerOnly.WriteAtomically(Path.Combine(destination, Path.GetFileName(file)), File.ReadAllBytes(resolved));
            }
        }

        foreach (var subdir in Directory.EnumerateDirectories(source))
        {
            var resolved = ResolveDirectory(subdir);
            if (Directory.Exists(resolved))
            {
                CopyTree(resolved, Path.Combine(destination, Path.GetFileName(subdir)), visited, depth + 1);
            }
        }
    }

    private static string ResolveDirectory(string path) =>
        Directory.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path;

    private static string? ResolveFile(string path)
    {
        var resolved = File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path;
        return File.Exists(resolved) ? resolved : null;
    }

    private static bool IsSafeName(string name) =>
        name.Length > 0
        && !string.Equals(name, ".", StringComparison.Ordinal)
        && !string.Equals(name, "..", StringComparison.Ordinal)
        && !name.Contains('/', StringComparison.Ordinal)
        && !name.Contains('\\', StringComparison.Ordinal);
}
