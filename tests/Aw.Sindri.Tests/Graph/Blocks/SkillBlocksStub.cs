using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>Skill blocks as if loaded from a folder: each manifest entry becomes a loaded block of the skill named by its id in camelCase.</summary>
/// <param name="manifests">The blocks.</param>
internal sealed class SkillBlocksStub(params SkillBlockManifest[] manifests) : ISkillBlocks
{
    public string Folder => "/toolkit/skills";

    public IReadOnlyList<LoadedSkillBlock> Loaded { get; } = [.. manifests.OrderBy(static m => m.Name, StringComparer.Ordinal).Select(static m => new LoadedSkillBlock(SkillOf(m.Name), m, SkillDescriptors.Build(m).Value, $"/toolkit/skills/{SkillOf(m.Name)}/block.yaml", SkillDescriptors.HashOf(m)))];

    public IReadOnlyList<SkippedSkillBlock> Skipped => [];

    public SkillBlocks LoadFolder(string folder) => new(Loaded, Skipped);

    // 'bug-fix-orchestrator' is the block of the skill folder 'bugFixOrchestrator'
    private static string SkillOf(string id) => string.Concat(id.Split('-').Select(static (part, i) => i == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..]));
}
