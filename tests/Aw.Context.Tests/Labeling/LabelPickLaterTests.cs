using Aw.Context.Core;
using Aw.Context.Core.Extract;
using Aw.Context.Core.Models;
using Aw.Context.Core.Trust;
using Aw.Context.Infrastructure.Labeling;
using Aw.Context.Infrastructure.Scrubbing;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Extract;
using Microsoft.Extensions.Time.Testing;
using static Aw.Context.Tests.Labeling.LabelClusters;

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

    private async Task<LabelPass> Refresh(int clusters, int maxTokens, params ScrubPattern[] patterns)
    {
        var pass = await Labeler().Label(Clusters(clusters), patterns, maxTokens, _pick, Ct);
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

    [Fact]
    public async Task A_waiting_name_is_scrubbed_with_the_patterns_of_the_refresh_that_sends_it_to_Jev()
    {
        _ = await Refresh(1, Cap);

        var second = await Refresh(1, Raised, new ScrubPattern("word", "Feature"));

        var options = Assert.Single(Assert.Single(_jev.Asked).Questions).Options;
        Assert.DoesNotContain(options, static o => o.Contains("Feature", StringComparison.Ordinal));
        Assert.DoesNotContain("Feature", Assert.Single(second.Labels).Label, StringComparison.Ordinal);
    }

    // The model's answer for the new clusters names nothing and takes the cap, so their second pack is never sent.
    [Fact]
    public async Task A_cap_reached_before_a_new_cluster_is_named_keeps_its_042_and_its_tokens_beside_a_waiting_pick()
    {
        _ = await Refresh(1, Cap);
        _fake.Responder = static _ => "no labels here";

        var second = await Refresh(61, Cap + 10);

        Assert.Contains("named no cluster", second.Unavailable, StringComparison.Ordinal);
        Assert.Equal(Cap, second.Spent);
        Assert.Equal(0, JevQuestions());
        Assert.Equal("Feature c00", Assert.Single(second.Labels).Label);
    }

    [Fact]
    public async Task A_pick_that_Jev_could_not_answer_for_another_reason_is_finished()
    {
        _jev.Script = FakeChoicePort.Failing(rejected: false, "network-error");
        var first = await Refresh(1, Raised);
        Assert.Equal("network-error", first.PickUnavailable);
        _jev.Script = null;

        var second = await Refresh(1, Raised);

        Assert.Equal("Feature c00", Assert.Single(second.Labels).Label);
        _ = Assert.Single(_jev.Asked);
        _ = Assert.Single(_fake.Requests);
    }

    // A small Jev input cap makes a pack of each question, and the token cap has room for one of them.
    [Fact]
    public async Task Only_the_questions_that_never_went_out_are_asked_later()
    {
        _jev.Cap = 300;
        var first = await Refresh(2, Cap + 90);
        Assert.Equal("token-cap", first.PickUnavailable);
        _ = Assert.Single(_jev.Asked);

        _ = await Refresh(2, Raised);

        Assert.Equal(2, _jev.Asked.Count);
        Assert.Equal("c01", Assert.Single(_jev.Asked[1].Questions).Key);
        _ = Assert.Single(_fake.Requests);
    }

    [Fact]
    public async Task A_refresh_of_finished_labels_looks_up_no_waiting_key()
    {
        _ = await Refresh(1, Raised);

        _ = await Refresh(1, Raised);

        Assert.DoesNotContain(_cache.Asked[^1], static k => k.EndsWith("/pick", StringComparison.Ordinal));
    }

    private static string Named(List<string> ids) =>
        "[" + string.Join(',', ids.Select(static id => $$"""{"id":"{{id}}","labels":["Feature {{id}}","Other {{id}}"]}""")) + "]";
}
