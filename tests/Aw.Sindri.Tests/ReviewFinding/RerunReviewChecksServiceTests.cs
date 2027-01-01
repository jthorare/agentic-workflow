using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.RerunReviewChecks;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.ReviewFinding;

/// <summary>Run the failed checks of a pull request again, by a person's press (issue 2980).</summary>
[Lane(TestLane.Unit)]
public sealed class RerunReviewChecksServiceTests
{
    private static readonly string _head = new('a', 40);
    private readonly SliceHarness _h = new();
    private readonly FakePullRequests _forge = new(["github.com"]) { SelfLogin = "sindri-bot" };
    private readonly FakePull _pull;
    private readonly Microsoft.Extensions.Time.Testing.FakeTimeProvider _clock = new();
    private RerunOnce? _once;

    public RerunReviewChecksServiceTests()
    {
        _pull = _forge.Add(new PullRepo("github.com", "acme", "api"), 1, "feat/retry", _head);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(CallerClass.Session)]
    [InlineData(CallerClass.Service)]
    public async Task Only_a_person_may_run_them_again(CallerClass who)
    {
        var told = await Rerun(who);

        Assert.Equal(SindriErrors.AuthRefused.Code, told.Error.Code);
        Assert.Empty(_forge.Reruns);
    }

    [Theory]
    [InlineData("mate")]
    [InlineData("phone")]
    [InlineData("terminal")]
    public async Task The_mate_a_paired_phone_and_a_terminal_may_not(string who)
    {
        var caller = who switch
        {
            "mate" => Caller(CallerClass.Human) with { IsMate = true },
            "phone" => CallerContext.Remote(DeviceId.New(_h.Ids), _h.Ids),
            _ => Caller(CallerClass.Human) with { Terminal = true },
        };

        var told = await Rerun(caller);

        Assert.Equal(SindriErrors.AuthRefused.Code, told.Error.Code);
        Assert.Empty(_forge.Reruns);
    }

    [Fact]
    public async Task A_press_runs_the_checks_of_that_commit_and_says_how_many()
    {
        _forge.RerunTaken = 2;

        var told = await Rerun();

        Assert.Equal((2, false), (told.Value.Rerun, told.Value.Unsure));
        Assert.Equal((_pull.Link, _head), Assert.Single(_forge.Reruns));
    }

    [Fact]
    public async Task A_refusal_of_GitHub_is_said_in_its_own_words()
    {
        _forge.RerunRefusal = SindriErrors.ForgeRepoRefused.With("AW-FORGE-007: Resource not accessible by personal access token");

        var told = await Rerun();

        Assert.Equal(SindriErrors.ReviewChecksNotRerun.Code, told.Error.Code);
        Assert.Equal("GitHub refused to run the checks again. Resource not accessible by personal access token", told.Error.Message);
    }

    [Fact]
    public async Task A_lost_answer_is_said_as_unsure()
    {
        _forge.RerunRefusal = SindriErrors.ForgeUnavailable.With("GitHub did not answer");

        var told = await Rerun();

        Assert.True(told.Value.Unsure);
    }

    [Fact]
    public async Task A_newer_commit_than_the_one_seen_runs_nothing()
    {
        _pull.HeadSha = new string('b', 40);

        var told = await Rerun();

        Assert.Contains("newer commits", told.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_forge.Reruns);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_same_press_twice_asks_GitHub_once_also_after_a_lost_answer(bool lost)
    {
        _forge.RerunTaken = 1;
        _forge.RerunRefusal = lost ? SindriErrors.ForgeUnavailable.With("GitHub did not answer") : null;

        var first = await Rerun();
        _forge.RerunRefusal = null;
        var again = await Rerun();

        Assert.Equal(first.Value, again.Value);
        _ = Assert.Single(_forge.Reruns);

        _clock.Advance(TimeSpan.FromSeconds(61));
        _ = await Rerun();

        Assert.Equal(2, _forge.Reruns.Count);
    }

    [Fact]
    public async Task The_checks_GitHub_left_out_are_passed_on()
    {
        _forge.RerunTaken = 1;
        _forge.RerunLeft.Add(new PullRefusedCheck("scan", "Not rerequestable"));

        var told = await Rerun();

        Assert.Equal(new PullRefusedCheck("scan", "Not rerequestable"), Assert.Single(told.Value.Refused));
    }

    private CallerContext Caller(CallerClass who) => new(who, Terminal: false, "test", _h.Ids.New<CommandId>(), _h.Ids.New<CorrelationId>(), Repo: null);

    private Task<Result<RerunReviewChecksResponse>> Rerun(CallerClass who = CallerClass.Human) => Rerun(Caller(who));

    private async Task<Result<RerunReviewChecksResponse>> Rerun(CallerContext context)
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Review: new PrReviewSettings("joi-example"))).Value;
        _ = await _h.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
        using var caller = _h.Callers.Enter(context);
        return await new RerunReviewChecksService(_h.Callers, new ReviewPullLinks(_h.Profiles, new Repos(), Facts()), _forge, _once ??= new RerunOnce(_clock)).Handle(new RerunReviewChecksRequest("acme", "api", 1, _head), Token);
    }

    private static FakeReviewFacts Facts()
    {
        var pull = new ReviewPull("acme/api", 1, "Add retry budget", "someone-else", Draft: false, new DateTimeOffset(2025, 12, 29, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2025, 12, 31, 12, 0, 0, TimeSpan.Zero), _head, [], [], ReviewersRead: true, [], Url: "https://github.com/acme/api/pull/1");
        return new FakeReviewFacts().With(new ReviewFactsSnapshot([pull], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, [])));
    }

    private sealed class Repos : IReviewRepos
    {
        private static readonly string[] _synced = ["acme/api"];

        public ValueTask<Result<IReadOnlyList<string>>> Synced(CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<string>>>(_synced);
    }
}
