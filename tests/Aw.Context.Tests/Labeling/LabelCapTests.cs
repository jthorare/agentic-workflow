using System.Globalization;
using Aw.Context.Core.Extract;
using Aw.Context.Core.Models;
using Aw.Context.Infrastructure.Labeling;
using Aw.Context.Infrastructure.Scrubbing;
using Aw.Context.Testing.Extract;
using Aw.Kernel;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Labeling;

/// <summary>A labeling pass that reaches 'context.labeling.maxTokens' after some packs answered: 60 clusters are a pack of 50 and one of 10, and the first pack's cost leaves no room for the second.</summary>
[Trait("Lane", "unit")]
public sealed class LabelCapTests
{
    private const int Cap = 10_000;

    private readonly CostlyModel _model = new(cost: Cap - 100);
    private readonly RedactionScrubberFactory _scrubbers = new(new FakeTimeProvider());
    private readonly List<FileCluster> _clusters = [.. Enumerable.Range(0, 60).Select(static i => new FileCluster(ClusterId.From(Id(i)), [string.Create(CultureInfo.InvariantCulture, $"src/f{i}/a.ts")], 0.7))];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Id(int i) => string.Create(CultureInfo.InvariantCulture, $"c{i:D2}");

    [Fact]
    public async Task A_pass_that_reaches_its_cap_keeps_the_labels_it_has_and_says_incomplete()
    {
        var pass = await new ModelLabeler(_model, _scrubbers).Label(_clusters, [], Cap, options: null, Ct);

        Assert.True(pass.IsSuccess, pass.IsError ? pass.Error.Message : null);
        Assert.False(pass.Value.Complete);
        Assert.Null(pass.Value.Unavailable);
        Assert.Equal(Enumerable.Range(0, 50).Select(Id), pass.Value.Labels.Select(static l => l.Id.Value), StringComparer.Ordinal);
        Assert.Equal(Cap - 100, pass.Value.Spent);
        _ = Assert.Single(_model.Asked);
    }

    [Fact]
    public async Task The_pass_after_a_capped_one_asks_only_about_the_clusters_with_no_label_and_the_one_after_that_asks_nothing()
    {
        var labeler = new CachingLabeler(new ModelLabeler(_model, _scrubbers), new FakeLabelCache(), _scrubbers);

        var capped = await labeler.Label(_clusters, [], Cap, options: null, Ct);
        var second = await labeler.Label(_clusters, [], Cap, options: null, Ct);
        var third = await labeler.Label(_clusters, [], Cap, options: null, Ct);

        Assert.True(capped.IsSuccess, capped.IsError ? capped.Error.Message : null);
        Assert.False(capped.Value.Complete);
        Assert.Equal([50, 10], _model.Asked.Select(static ids => ids.Count));
        Assert.Equal(Enumerable.Range(50, 10).Select(Id), _model.Asked[1], StringComparer.Ordinal);
        Assert.True(second.Value.Complete);
        Assert.Equal(60, third.Value.Labels.Count);
    }

    // Names every cluster it is shown, at a fixed cost per call.
    private sealed class CostlyModel(int cost) : IModelPort
    {
        public List<List<string>> Asked { get; } = [];

        public ValueTask<Result<ModelAnswer>> Ask(ModelRequest request, CancellationToken cancellationToken)
        {
            var ids = Enumerable.Range(0, 60).Select(Id).Where(id => request.Prompt.Contains('\n' + id + ": ", StringComparison.Ordinal)).ToList();
            Asked.Add(ids);
            var answer = "[" + string.Join(',', ids.Select(static id => $$"""{"id":"{{id}}","label":"Feature {{id}}"}""")) + "]";
            return ValueTask.FromResult<Result<ModelAnswer>>(new ModelAnswer(answer, InputTokens: cost, OutputTokens: 0));
        }
    }
}
