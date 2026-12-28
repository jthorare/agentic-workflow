using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Infrastructure.Skills;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Tests.Sandbox.Egress;

namespace Aw.Sindri.Tests.Skills;

/// <summary>The skill blocks of a running serve follow their manifests on disk (issue 5941). Real files in a temp folder, so the integration lane.</summary>
[Lane(TestLane.Integration)]
public sealed class SkillBlockRegistryTests : IDisposable
{
    private readonly TempDirectory _folder = new();
    private readonly string _manifest;
    private readonly string _first = File.ReadAllText(Path.Combine(SkillFixtures.Folder, "review", "block.yaml"));
    private DateTime _written = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public SkillBlockRegistryTests()
    {
        _manifest = Path.Combine(_folder.Path, "review", "block.yaml");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(_manifest)!);
        Write(_first);
    }

    public void Dispose() => _folder.Dispose();

    // why: each write gets its own time, so two writes within the file system's time step still differ
    private void Write(string text)
    {
        File.WriteAllText(_manifest, text);
        _written = _written.AddSeconds(1);
        File.SetLastWriteTimeUtc(_manifest, _written);
    }

    private string WithAReadyInput() => _first
        .Replace("required: true } }", "required: true }, ready: { type: text, label: Ready, required: false } }", StringComparison.Ordinal)
        .Replace("args: [\"{pr}\"]", "args: [\"{pr}\", \"{ready}\"]", StringComparison.Ordinal);

    private static IEnumerable<string> Problems(RunSkillBlock block) =>
        block.CheckConfig(new JsonObject { ["skill"] = "review", ["inputs"] = new JsonObject { ["pr"] = "1", ["ready"] = "--ready" } }).Select(static p => p.Problem);

    [Fact]
    public void A_changed_manifest_is_what_the_next_validation_and_launch_read()
    {
        var registry = new SkillBlockRegistry(_folder.Path);
        var block = new RunSkillBlock(registry);
        var pinned = Assert.Single(registry.Loaded);
        Assert.Contains(Problems(block), static p => p.Contains("'ready' is not an input of review", StringComparison.Ordinal));

        Write(WithAReadyInput());

        Assert.Empty(Problems(block));
        Assert.Equal(["pr", "ready"], Assert.Single(registry.Loaded).Manifest.Inputs.Select(static i => i.Key), StringComparer.Ordinal);
        Assert.Equal(["pr"], pinned.Manifest.Inputs.Select(static i => i.Key), StringComparer.Ordinal);   // what a run in flight holds does not change
    }

    [Fact]
    public void A_broken_new_manifest_keeps_the_last_good_block_and_names_the_reason()
    {
        var registry = new SkillBlockRegistry(_folder.Path);
        var good = Assert.Single(registry.Loaded);

        Write("schema: 1\nblocks: [");

        Assert.Equal(good.ManifestHash, Assert.Single(registry.Loaded).ManifestHash, StringComparer.Ordinal);
        var skipped = Assert.Single(registry.Skipped);
        Assert.Equal(("review", _manifest), (skipped.Name, skipped.Path));
        Assert.Contains("YAML", skipped.Reason, StringComparison.Ordinal);

        Write(WithAReadyInput());

        Assert.Empty(registry.Skipped);
        Assert.NotEqual(good.ManifestHash, Assert.Single(registry.Loaded).ManifestHash, StringComparer.Ordinal);
    }

    [Fact]
    public void A_manifest_missing_for_a_moment_keeps_the_block_and_a_broken_one_written_back_still_has_it_to_fall_back_on()
    {
        var registry = new SkillBlockRegistry(_folder.Path);
        var good = Assert.Single(registry.Loaded);

        File.Delete(_manifest);

        Assert.Equal(good.ManifestHash, Assert.Single(registry.Loaded).ManifestHash, StringComparer.Ordinal);
        Assert.Equal("its block.yaml is missing", Assert.Single(registry.Skipped).Reason);

        Write("schema: 1\nblocks: [");

        Assert.Equal(good.ManifestHash, Assert.Single(registry.Loaded).ManifestHash, StringComparer.Ordinal);
        Assert.Contains("YAML", Assert.Single(registry.Skipped).Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_removed_skill_folder_takes_its_block_with_it(bool manifestWentFirst)
    {
        var registry = new SkillBlockRegistry(_folder.Path);
        _ = Assert.Single(registry.Loaded);
        if (manifestWentFirst)
        {
            File.Delete(_manifest);
            _ = Assert.Single(registry.Loaded);
        }

        Directory.Delete(Path.GetDirectoryName(_manifest)!, recursive: true);

        Assert.Empty(registry.Loaded);
        Assert.Empty(registry.Skipped);
    }

    [Fact]
    public void A_skill_added_while_serve_runs_is_loaded()
    {
        var registry = new SkillBlockRegistry(_folder.Path);
        _ = Assert.Single(registry.Loaded);
        var added = Path.Combine(_folder.Path, "second");
        _ = Directory.CreateDirectory(added);

        File.WriteAllText(Path.Combine(added, "block.yaml"), _first.Replace("- id: review", "- id: second", StringComparison.Ordinal).Replace("findings:", "notes:", StringComparison.Ordinal));

        Assert.Equal(["review", "second"], registry.Loaded.Select(static b => b.Manifest.Name), StringComparer.Ordinal);
        Assert.Empty(registry.Skipped);
    }

    [Fact]
    public void A_change_to_SKILL_md_alone_is_read()
    {
        var markdown = Path.Combine(Path.GetDirectoryName(_manifest)!, "SKILL.md");
        var text = File.ReadAllText(Path.Combine(SkillFixtures.Folder, "review", "SKILL.md"));
        File.WriteAllText(markdown, text);
        var registry = new SkillBlockRegistry(_folder.Path);
        var before = Assert.Single(registry.Loaded).SkillMdSha;

        File.WriteAllText(markdown, text + "\nOne more line.\n");

        Assert.NotEqual(before, Assert.Single(registry.Loaded).SkillMdSha, StringComparer.Ordinal);
    }
}
