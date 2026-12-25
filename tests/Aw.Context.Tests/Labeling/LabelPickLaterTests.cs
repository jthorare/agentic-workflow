using System.Globalization;
using Aw.Context.Core;
using Aw.Context.Core.Extract;
using Aw.Context.Core.Models;
using Aw.Context.Infrastructure.Labeling;
using Aw.Context.Infrastructure.Scrubbing;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Extract;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Labeling;

/// <summary>A pick the token cap stopped is owed: a later pass asks Jev about those clusters and never asks the model to name them again. 60 clusters are a model pack of 50 and one of 10.</summary>
[Trait("Lane", "unit")]
public sealed class LabelPickLaterTests
{
    private const int Cap = 10_000;
    private const int Raised = 400_000;
    private static readonly LabelOptions _pick = new(Pick: true, Candidates: 3);

    private readonly FakeModelPort _fake = new() { Responder = static request => Named(Asked(request)) };
    private readonly FakeChoicePort _jev = new();
    private readonly FakeLabelCache _cache = new();
    private readonly RedactionScrubberFactory _scrubbers = new(new FakeTimeProvider());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The model's first answer takes the whole cap, so there is no room left to ask Jev.
    private CachingLabeler Labeler() => new(new ModelLabeler(new CostlyModel(_fake, Cap), _scrubbers, _jev), _cache, _scrubbers, _jev);

    private async Task<LabelPass> Refresh(int clusters, int maxTokens)
    {
        var pass = await Labeler().Label(Clusters(clusters), [], maxTokens, _pick, Ct);
        Assert.True(pass.IsSuccess, pass.IsError ? pass.Error.Message : null);
        return pass.Value;
    }

    private int JevQuestions() => _jev.Asked.Sum(static a => a.Questions.Count);

    [Fact]
    public async Task The_refresh_after_a_capped_pick_asks_Jev_about_those_clusters_without_naming_them_again()
    {
        var capped = await Refresh(60, Cap);
        Assert.Equal("token-cap", capped.PickUnavailable);
        Assert.Equal(0, JevQuestions());

        var second = await Refresh(60, Raised);

        Assert.Equal([50, 10], _fake.Requests.Select(static r => Asked(r).Count));
        Assert.Equal(60, JevQuestions());
        Assert.Equal(60, second.Labels.Count(static l => string.Equals(l.Label, "tabs", StringComparison.Ordinal)));
        Assert.Null(second.PickUnavailable);

        var third = await Refresh(60, Raised);

        Assert.Equal(2, _fake.Requests.Count);
        Assert.Equal(60, JevQuestions());
        Assert.Equal(60, third.Labels.Count);
    }

    [Fact]
    public async Task A_pick_that_still_has_no_room_keeps_the_first_name_without_a_model_call_and_stays_owed()
    {
        _ = await Refresh(1, Cap);

        var again = await Refresh(1, 1);

        Assert.Equal("Feature c00", Assert.Single(again.Labels).Label);
        Assert.Equal("token-cap", again.PickUnavailable);

        var raised = await Refresh(1, Raised);

        Assert.Equal("tabs", Assert.Single(raised.Labels).Label);
        _ = Assert.Single(_fake.Requests);
        Assert.Equal(1, JevQuestions());
    }

    [Fact]
    public async Task A_refresh_whose_model_is_down_still_has_Jev_pick_the_clusters_that_are_owed()
    {
        _ = await Refresh(60, Cap);
        _fake.Fail = static _ => ContextErrors.SourceUnavailable.With("the model is down");

        var second = await Refresh(60, Raised);

        Assert.Equal(50, JevQuestions());
        Assert.Equal(50, second.Labels.Count);
        Assert.False(second.Complete);
        Assert.NotNull(second.Unavailable);
    }

    [Fact]
    public async Task A_label_saved_as_plain_text_is_finished_and_nothing_is_asked()
    {
        var cluster = Clusters(1)[0];
        var key = CachingLabeler.Key(cluster, _scrubbers.For([]).Value.Egress, _pick);
        _ = await _cache.Save([KeyValuePair.Create(key, "Tab groups")], Ct);

        var pass = await Refresh(1, Raised);

        Assert.Equal("Tab groups", Assert.Single(pass.Labels).Label);
        Assert.Empty(_fake.Requests);
        Assert.Equal(0, JevQuestions());
    }

    private static string Id(int i) => string.Create(CultureInfo.InvariantCulture, $"c{i:D2}");

    private static List<FileCluster> Clusters(int count) =>
        [.. Enumerable.Range(0, count).Select(static i => new FileCluster(ClusterId.From(Id(i)), [string.Create(CultureInfo.InvariantCulture, $"src/f{i}/a.ts")], 0.7) { FileName = "tabs" })];

    private static List<string> Asked(ModelRequest request) =>
        [.. Enumerable.Range(0, 100).Select(Id).Where(id => request.Prompt.Contains('\n' + id + ": ", StringComparison.Ordinal))];

    private static string Named(List<string> ids) =>
        "[" + string.Join(',', ids.Select(static id => $$"""{"id":"{{id}}","labels":["Feature {{id}}","Other {{id}}"]}""")) + "]";
}
