using Aw.Evidence.Core.Design;
using Aw.Evidence.Core.Runs;
using Aw.Evidence.Tests.Schemas;

namespace Aw.Evidence.Tests.Examples;

/// <summary>
/// The example files the ui-evidence skill ships are what agents copy, so each one reads cleanly through the reader the tool
/// uses for that file (issue 4514: the parity example kept the pre-cutover shape and gh-publish refused a file built from it).
/// </summary>
public sealed class ShippedExampleTests
{
    private static byte[] Example(string name) =>
        File.ReadAllBytes(Path.Combine(EvidenceSchemaTests.RepoRoot(), "skills", "ui-evidence", "examples", "design-parity", name));

    [Fact, Trait("Lane", "integration")]   // reads skills/ui-evidence/examples/
    public void The_parity_example_reads_as_the_parity_summary_gh_publish_takes()
    {
        var summary = RunFileReader.Parity(Example("example-parity.json"), TestJson.Options);

        Assert.True(summary.IsSuccess, summary.IsError ? summary.Error.ToString() : null);
        Assert.Equal(ParitySummary.SchemaName, summary.Value.Schema);
        Assert.NotEmpty(summary.Value.Frames);
    }

    [Fact, Trait("Lane", "integration")]   // reads skills/ui-evidence/examples/
    public void The_manifest_example_reads_as_the_manifest_parity_takes()
    {
        var manifest = ManifestReader.Read(Example("example-manifest.json"), TestJson.Options);

        Assert.True(manifest.IsSuccess, manifest.IsError ? manifest.Error.ToString() : null);
        Assert.NotEmpty(manifest.Value.Frames);
    }
}
