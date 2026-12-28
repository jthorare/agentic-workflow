using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features;
using Aw.Sindri.Features.PostReviewFinding;
using Aw.Sindri.Features.SendReviewFix;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.ReviewFinding;

/// <summary>One finding of a review, posted as a comment on its line by a person's press (issue 6742).</summary>
[Lane(TestLane.Unit)]
public sealed class PostReviewFindingServiceTests
{
    private const string Text = "This loses the second write.";
    private static readonly string _head = new('a', 40);
    private readonly SliceHarness _h = new();
    private readonly FakePullRequests _forge = new(["github.com"]) { SelfLogin = "sindri-bot" };
    private readonly FakePull _pull;

    public PostReviewFindingServiceTests()
    {
        _pull = _forge.Add(new PullRepo("github.com", "acme", "api"), 1, "feat/retry", _head);
        _pull.Author = "someone-else";
        _pull.Files = [new PullFile("src/Sync.cs", PreviousPath: null, PullFileStatus.Modified, 3, 0, "@@ -40,0 +41,3 @@\n+a\n+b\n+c")];
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_person_posts_one_comment_on_the_findings_line_also_on_a_contributors_pull_request()
    {
        var posted = await Post();

        Assert.False(posted.Value.Already);
        var review = Assert.Single(_pull.Reviews.Values);
        Assert.Equal((_head, PullReviewVerdict.Comment, string.Empty), (review.ExpectedHead, review.Verdict, review.Body));
        Assert.Equal(new PullReviewComment("src/Sync.cs", 42, Text), Assert.Single(review.Comments));
    }

    [Fact]
    public async Task A_second_press_posts_nothing_also_with_the_text_changed()
    {
        _ = await Post();

        var again = await Post(text: "Said another way.");

        Assert.True(again.Value.Already);
        Assert.Equal(Text, Assert.Single(Assert.Single(_pull.Reviews.Values).Comments).Body);
    }

    [Fact]
    public async Task Another_finding_on_the_same_line_is_posted_too()
    {
        _ = await Post();

        var other = await Post(text: "And it leaks.", finding: "And it leaks.");

        Assert.False(other.Value.Already);
        Assert.Equal(2, _pull.Reviews.Count);
    }

    [Theory]
    [InlineData(CallerClass.Session)]
    [InlineData(CallerClass.Service)]
    public async Task Only_a_person_may_post(CallerClass who)
    {
        var told = await Post(who);

        Assert.Equal(SindriErrors.AuthRefused.Code, told.Error.Code);
        Assert.Empty(_pull.Reviews);
    }

    [Fact]
    public async Task A_head_that_moved_posts_nothing_and_says_so()
    {
        _pull.HeadSha = new string('b', 40);

        var told = await Post();

        Assert.Contains("newer commits", told.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_pull.Reviews);
    }

    [Fact]
    public async Task A_line_GitHub_will_not_take_is_said_in_plain_words()
    {
        var told = await Post(line: 900);

        Assert.Contains("refused the comment on that line", told.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_pull.Reviews);
    }

    [Fact]
    public async Task A_lost_answer_is_said_as_unsure_and_the_next_press_posts_nothing_twice()
    {
        _forge.ReviewAnswerLost = SindriErrors.ForgeUnavailable.With("GitHub did not answer");

        var first = await Post();
        _forge.ReviewAnswerLost = null;
        var again = await Post();

        Assert.True(first.Value.Unsure);
        Assert.True(again.Value.Already);
        _ = Assert.Single(_pull.Reviews);
    }

    [Fact]
    public async Task The_same_finding_of_a_later_commit_at_its_place_is_already_posted()
    {
        _ = await Post();
        _pull.HeadSha = new string('b', 40);

        var later = await Post(head: new string('b', 40));

        Assert.True(later.Value.Already);
        _ = Assert.Single(_pull.Reviews);
    }

    private static ReviewPull Pull() =>
        new("acme/api", 1, "Add retry budget", "someone-else", Draft: false, new DateTimeOffset(2025, 12, 29, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2025, 12, 31, 12, 0, 0, TimeSpan.Zero), _head, [], [], ReviewersRead: true, [], Url: "https://github.com/acme/api/pull/1");

    private async Task<Result<PostReviewFindingResponse>> Post(CallerClass who = CallerClass.Human, int line = 42, string text = Text, string finding = Text, string? head = null)
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Review: new PrReviewSettings("joi-example"))).Value;
        _ = await _h.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
        using var caller = _h.Callers.Enter(new CallerContext(who, Terminal: false, "test", _h.Ids.New<CommandId>(), _h.Ids.New<CorrelationId>(), Repo: null));
        return await Service().Handle(new PostReviewFindingRequest("acme", "api", 1, head ?? _head, "src/Sync.cs", line, text, finding), Token);
    }

    private PostReviewFindingService Service()
    {
        var facts = new FakeReviewFacts().With(new ReviewFactsSnapshot([Pull()], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, [])));
        return new PostReviewFindingService(_h.Callers, new ReviewPullLinks(_h.Profiles, new Repos(), facts), _forge);
    }

    private sealed class Repos : IReviewRepos
    {
        private static readonly string[] _synced = ["acme/api"];

        public ValueTask<Result<IReadOnlyList<string>>> Synced(CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<string>>>(_synced);
    }
}
