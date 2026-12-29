using System.Globalization;
using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Features.EmbedCodeIndex;
using Aw.CodeIndex.Testing;

namespace Aw.CodeIndex.Tests.Build;

/// <summary>A profile that names another embedding model: the old model's vectors are not comparable with the new one's, and their texts are gone, so a build reads every file again.</summary>
public sealed class EmbeddingModelChangeTests
{
    private const string Another = "another-model:1";
    private const int Files = 201;
    private const string OneBatchRead = "structure 200 of 201 files";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly CodeIndexSettings _another = CodeIndexSettings.Default with
    {
        Embeddings = new EmbeddingsSettings(Enabled: true, CodeIndexSettings.DefaultEmbeddingsUrl, Another),
    };

    private static string PathOf(int file) => string.Create(CultureInfo.InvariantCulture, $"src/F{file:D3}.cs");

    private static BuildHarness Arrange(int files)
    {
        var harness = new BuildHarness();
        for (var i = 0; i < files; i++)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"F{i:D3}");
            _ = harness.Parser.With(PathOf(i), new ParseOutcome([Parsed.Method(name + ".M", 2) with { Body = "{ Work(); }" }]));
            _ = harness.Snapshot.WithFile(BuildHarness.First, PathOf(i), "class " + name);
        }

        return harness;
    }

    private static async Task<string?> EmbeddingsStamp(BuildHarness harness)
        => (await harness.Header())?.Layers.Single(l => l.Layer == LayerName.Embeddings).Stamp;

    [Fact, Trait("Lane", "unit")]
    public async Task Another_model_makes_every_symbol_a_candidate_again()
    {
        var harness = Arrange(3);
        _ = await harness.BuildAndEmbed(BuildHarness.First, cancellationToken: Token);
        harness.Settings = _another;

        var response = await harness.BuildAndEmbed(BuildHarness.First, cancellationToken: Token);

        Assert.Equal(3, response.Made);
        Assert.Equal(0, response.Carried);
        Assert.Equal(Another, await EmbeddingsStamp(harness));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_embed_run_before_that_build_says_why_and_keeps_the_old_stamp()
    {
        var harness = Arrange(3);
        _ = await harness.BuildAndEmbed(BuildHarness.First, cancellationToken: Token);
        harness.Settings = _another;

        var result = await harness.Embed.Handle(new EmbedCodeIndexRequest(harness.Repo, new Progress<string>()), Token);

        Assert.True(result.IsError);
        Assert.Equal(CodeIndexErrors.PinMismatch.Code, result.Error.Code);
        Assert.Equal(FakeEmbedder.DefaultModel, await EmbeddingsStamp(harness));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stopped_build_under_another_model_goes_on_where_it_was()
    {
        var harness = Arrange(Files);
        _ = await harness.BuildAndEmbed(BuildHarness.First, cancellationToken: Token);
        harness.Settings = _another;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await harness.Build(BuildHarness.First, new StopAt(OneBatchRead, stop), stop.Token));
        var before = harness.Parser.Parsed;

        var response = await harness.BuildAndEmbed(BuildHarness.First, cancellationToken: Token);

        Assert.Equal([PathOf(200)], harness.Parser.ParsedPaths.Skip(before), StringComparer.Ordinal);
        Assert.Equal(Files, response.Made);
    }
}
