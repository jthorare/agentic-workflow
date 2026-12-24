using System.Globalization;
using Aw.Context.Core.Extract;
using Aw.Context.Core.Models;
using Aw.Context.Infrastructure.Labeling;
using Aw.Context.Infrastructure.Scrubbing;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Extract;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Labeling;

/// <summary>A labeling pass that reaches 'context.labeling.maxTokens' after some packs answered: 60 clusters are a pack of 50 and one of 10, and the first pack's cost leaves no room for the second.</summary>
[Trait("Lane", "unit")]
public sealed class LabelCapTests
{
    private const int Cap = 10_000;

    private readonly FakeModelPort _fake = new() { Responder = static request => Named(Asked(request)) };
    private readonly CostlyModel _model;
    private readonly RedactionScrubberFactory _scrubbers = new(new FakeTimeProvider());
    private readonly List<FileCluster> _clusters = Clusters(60);

    public LabelCapTests()
    {
        _model = new(_fake, Cap - 100);
    }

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
        _ = Assert.Single(_fake.Requests);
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
        Assert.Equal([50, 10], _fake.Requests.Select(static r => Asked(r).Count));
        Assert.Equal(Enumerable.Range(50, 10).Select(Id), Asked(_fake.Requests[1]), StringComparer.Ordinal);
        Assert.True(second.Value.Complete);
        Assert.Equal(60, third.Value.Labels.Count);
    }

    // Two packs of 50 with the pick on: the second one would fit, but it would leave no room to ask Jev about the labels.
    [Fact]
    public async Task A_capped_pass_with_the_pick_on_still_has_Jev_pick_the_labels_it_named()
    {
        var jev = new FakeChoicePort();
        var labeler = new ModelLabeler(new CostlyModel(_fake, 14_000), _scrubbers, jev);

        var pass = await labeler.Label(Clusters(100), [], 20_000, new LabelOptions(Pick: true, Candidates: 3), Ct);

        Assert.True(pass.IsSuccess, pass.IsError ? pass.Error.Message : null);
        Assert.False(pass.Value.Complete);
        _ = Assert.Single(_fake.Requests);
        Assert.Equal(50, jev.Asked.Sum(static a => a.Questions.Count));
        Assert.Equal(50, pass.Value.Chosen?.Jev);
        Assert.Null(pass.Value.PickUnavailable);
    }

    [Fact]
    public async Task A_pass_that_reaches_its_cap_before_it_named_a_cluster_is_042()
    {
        _fake.Responder = static _ => "no labels here";

        var pass = await new ModelLabeler(_model, _scrubbers).Label(_clusters, [], Cap, options: null, Ct);

        Assert.True(pass.IsError);
        Assert.Equal("SND-CONTEXT-042", pass.Error.Code);
        Assert.StartsWith("the model answered and named no cluster", pass.Error.Message, StringComparison.Ordinal);
    }

    private static List<FileCluster> Clusters(int count) =>
        [.. Enumerable.Range(0, count).Select(static i => new FileCluster(ClusterId.From(Id(i)), [string.Create(CultureInfo.InvariantCulture, $"src/f{i}/a.ts")], 0.7) { FileName = "tabs" })];

    private static List<string> Asked(ModelRequest request) =>
        [.. Enumerable.Range(0, 100).Select(Id).Where(id => request.Prompt.Contains('\n' + id + ": ", StringComparison.Ordinal))];

    private static string Named(List<string> ids) => "[" + string.Join(',', ids.Select(static id => $$"""{"id":"{{id}}","label":"Feature {{id}}"}""")) + "]";
}
