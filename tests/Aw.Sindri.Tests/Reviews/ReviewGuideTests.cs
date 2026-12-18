using Aw.Judge.Core.Batching;
using Aw.Judge.Core.Config;
using Aw.Judge.Core.Ports;
using Aw.Judge.Core.Providers;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Host.Models;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>Jev 1.16 guided review breakdown: importance ordering, risk tags, diff regrouping, and heuristic fallback.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewGuideTests
{
    private static readonly IReadOnlyList<PullFile> _files =
    [
        new("packages.lock.json", PreviousPath: null, PullFileStatus.Modified, 200, 180, "@@ -1 +1 @@\n+lock"),
        new("tests/AuthServiceTests.cs", PreviousPath: null, PullFileStatus.Modified, 40, 5, "@@ -1 +1 @@\n+test"),
        new("src/Auth/TokenValidator.cs", PreviousPath: null, PullFileStatus.Modified, 85, 20, "@@ -1 +1 @@\n+auth"),
        new("src/Ui/Banner.axaml", PreviousPath: null, PullFileStatus.Modified, 12, 4, "@@ -1 +1 @@\n+ui"),
    ];

    [Fact]
    public void Heuristic_guide_orders_must_review_before_skim_tests_and_low_priority()
    {
        var guide = ReviewGuideBuilder.BuildHeuristic(new ReviewGuideInput("Tighten token validation", Body: null, _files));

        Assert.NotNull(guide);
        Assert.Equal("heuristic", guide.Source);
        Assert.Null(guide.Model);
        Assert.Equal(["Must review", "Worth a look", "Tests & verification", "Low priority"], guide.Sections.Select(static s => s.Title), StringComparer.Ordinal);
        Assert.Equal([false, false, true, true], guide.Sections.Select(static s => s.Folded));
        Assert.Contains("src/Auth/TokenValidator.cs", guide.Sections[0].Paths, StringComparer.Ordinal);
        Assert.Contains("auth", guide.Sections[0].Risks, StringComparer.Ordinal);
        Assert.Contains("packages.lock.json", guide.Sections[^1].Paths, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Jev_classifier_batches_non_mechanical_files_and_uses_jev_1_16_scores()
    {
        var fake = new FakeBatchClassifier(new BatchDecided(new Dictionary<string, BatchAnswer>(StringComparer.Ordinal)
        {
            ["imp:0"] = new ScoreBatchAnswer(2.9, 0.92, new Dictionary<string, double>(StringComparer.Ordinal)),
            ["role:0"] = new ChoiceBatchAnswer("logic", 0.9, new Dictionary<string, double>(StringComparer.Ordinal)),
            ["risk:0"] = new ChoiceBatchAnswer("auth", 0.88, new Dictionary<string, double>(StringComparer.Ordinal)),
            ["imp:1"] = new ScoreBatchAnswer(0.9, 0.85, new Dictionary<string, double>(StringComparer.Ordinal)),
            ["role:1"] = new ChoiceBatchAnswer("tests", 0.95, new Dictionary<string, double>(StringComparer.Ordinal)),
            ["risk:1"] = new ChoiceBatchAnswer("none", 0.9, new Dictionary<string, double>(StringComparer.Ordinal)),
            ["imp:2"] = new ScoreBatchAnswer(1.5, 0.8, new Dictionary<string, double>(StringComparer.Ordinal)),
            ["role:2"] = new ChoiceBatchAnswer("ui", 0.85, new Dictionary<string, double>(StringComparer.Ordinal)),
            ["risk:2"] = new ChoiceBatchAnswer("none", 0.8, new Dictionary<string, double>(StringComparer.Ordinal)),
        }));
        var classifier = new JevReviewGuideClassifier(() => fake, _ => ValueTask.FromResult<ProvidersConfig?>(null));

        var guide = await classifier.Classify(new ReviewGuideInput("Tighten token validation", "Details", _files), TestContext.Current.CancellationToken);

        Assert.NotNull(guide);
        Assert.Equal(("jev", JevModel.Id), (guide.Source, guide.Model));
        Assert.Equal(1, fake.Calls);
        // Mechanical lockfile was excluded from Jev's prompt (3 files x 3 questions = 9 questions).
        Assert.Equal(9, fake.LastRequest!.Questions.Count);
        Assert.Equal("src/Auth/TokenValidator.cs", Assert.Single(guide.Sections[0].Paths));
        Assert.Equal("auth", Assert.Single(guide.Sections[0].Risks));
    }

    [Fact]
    public async Task Jev_classifier_falls_back_to_heuristics_when_jev_is_unavailable()
    {
        var fake = new FakeBatchClassifier(new ProviderUnavailable("no-api-key"));
        var classifier = new JevReviewGuideClassifier(() => fake, _ => ValueTask.FromResult<ProvidersConfig?>(null));

        var guide = await classifier.Classify(new ReviewGuideInput("Tighten token validation", Body: null, _files), TestContext.Current.CancellationToken);

        Assert.NotNull(guide);
        Assert.Equal("heuristic", guide.Source);
        Assert.Null(guide.Model);
    }

    private sealed class FakeBatchClassifier(ProviderResult answer) : IBatchClassifier
    {
        public int Calls { get; private set; }

        public BatchRequest? LastRequest { get; private set; }

        public ValueTask<ProviderResult> Classify(BatchRequest request, ProvidersConfig? providers, IReadOnlyCollection<ProviderName>? allowed, CancellationToken cancellationToken)
        {
            Calls++;
            LastRequest = request;
            return ValueTask.FromResult(answer);
        }
    }
}
