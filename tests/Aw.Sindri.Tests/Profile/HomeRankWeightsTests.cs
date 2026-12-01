using Aw.Sindri.Core;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.HomeRoutes;

namespace Aw.Sindri.Tests.Profile;

/// <summary>The profile keys 'home.rank.weights.&lt;reason&gt;' (home spec §4.2): a weight from 0 to 9 per row reason that the Home list ranks by.</summary>
public sealed class HomeRankWeightsTests : IDisposable
{
    private const string Base = "schemaVersion: 1\nuser: thor\nrepos:\n  - { name: web, path: /work/web }\n";
    private static readonly HomeState[] _open = [HomeState.Open];
    private readonly ProfileFiles _files = new();

    public void Dispose() => _files.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SindriProfile WithWeights(params (string Reason, int Weight)[] weights) =>
        new(1, "thor", Home: new HomeSettings(new HomeRankSettings(weights.ToDictionary(static w => w.Reason, static w => w.Weight, StringComparer.Ordinal))));

    private static string[] ListOrder(HomeWeights weights)
    {
        HomeRow[] rows = [HomeFixture.Row("slack:dm:sam-0902", position: 1, kind: HomeKind.Dm), HomeFixture.Row("gh:review:a/b#7", position: 2, kind: HomeKind.ReviewRequested)];

        var page = HomePaging.Page(rows, [], new HomeQuery(Group: null, _open, After: null, Limit: 0), weights);

        return [.. page.Rows.Select(static r => r.Id.Value)];
    }

    [Fact, Trait("Lane", "unit")]
    public void With_no_weights_set_the_review_row_of_weight_5_beats_the_dm_row_of_weight_4()
    {
        Expect.Sequence(["gh:review:a/b#7", "slack:dm:sam-0902"], ListOrder(HomeSettings.Weights(new SindriProfile(1, "thor"))));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_dm_weight_of_9_moves_the_dm_row_above_an_equal_blocks_row_of_weight_5()
    {
        Expect.Sequence(["slack:dm:sam-0902", "gh:review:a/b#7"], ListOrder(HomeSettings.Weights(WithWeights(("dm", 9)))));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_reason_left_out_keeps_its_default_weight()
    {
        var weights = HomeSettings.Weights(WithWeights(("dm", 9)));

        Assert.Equal((9, 5, 6), (weights.Of(HomeKind.Dm), weights.Of(HomeKind.ReviewRequested), weights.Of(HomeKind.Question)));
    }

    [Fact, Trait("Lane", "unit")]
    public void No_profile_ranks_by_the_default_weights() => Assert.Equal(4, HomeSettings.Weights(profile: null).Of(HomeKind.Dm));

    [Theory, Trait("Lane", "unit")]
    [InlineData("dm", 12)]
    [InlineData("dm", -1)]
    [InlineData("dm", 10)]
    [InlineData("not-a-reason", 3)]
    public void A_weight_out_of_range_or_for_an_unknown_reason_is_refused_naming_its_key(string reason, int weight)
    {
        var error = ProfileRules.Check(WithWeights((reason, weight))).Error;

        Assert.Equal(SindriErrors.ProfileInvalid.Code, error.Code);
        Assert.Contains("home.rank.weights." + reason, error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("dm", 0)]
    [InlineData("dm", 9)]
    [InlineData("todo-due", 5)]
    public void A_weight_from_0_to_9_for_a_known_reason_passes(string reason, int weight) => Assert.False(ProfileRules.Check(WithWeights((reason, weight))).IsError);

    [Theory, Trait("Lane", "unit")]
    [InlineData(HomeKind.Dm, "dm")]
    [InlineData(HomeKind.ReviewRequested, "review-requested")]
    [InlineData(HomeKind.TodoDue, "todo-due")]
    public void A_reason_is_named_as_the_row_kind_is_on_the_wire(HomeKind kind, string name) => Assert.Equal(name, HomeKindNames.Of(kind));

    [Fact, Trait("Lane", "unit")]
    public void Every_row_kind_has_a_reason_name_a_profile_can_set()
    {
        foreach (var kind in Enum.GetValues<HomeKind>())
        {
            var name = HomeKindNames.Of(kind);
            Assert.False(ProfileRules.Check(WithWeights((name, 3))).IsError, name);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_yaml_profile_reads_the_weights_and_ranks_by_them()
    {
        _files.Write(Base + "home:\n  rank:\n    weights:\n      dm: 9\n");

        var profile = (await _files.Source.Load(Token)).Value.Profile;

        Expect.Sequence(["slack:dm:sam-0902", "gh:review:a/b#7"], ListOrder(HomeSettings.Weights(profile)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_weight_of_12_in_the_yaml_profile_is_a_profile_validation_error()
    {
        _files.Write(Base + "home:\n  rank:\n    weights:\n      dm: 12\n");

        var loaded = await _files.Source.Load(Token);

        Assert.Equal(SindriErrors.ProfileInvalid.Code, loaded.Error.Code);
    }
}
