using System.Text.Json.Nodes;
using Aw.Judge.Core.Batching;
using Aw.Judge.Core.Config;
using Aw.Judge.Core.Ports;
using Aw.Judge.Core.Providers;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Models;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>Jev 1.16 guided review breakdown: importance ordering, risk tags, diff regrouping, redaction before truncation, config reading, and heuristic fallback.</summary>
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
    public void Heuristic_risks_do_not_flag_tokenizer_or_token_count_files_as_auth()
    {
        IReadOnlyList<PullFile> files =
        [
            new("src/CodeIndex/Aw.CodeIndex.Core/Similarity/CloneTokenizer.cs", PreviousPath: null, PullFileStatus.Modified, 10, 2, "@@ -1 +1 @@\n+var t = 1;"),
            new("src/Context/Aw.Context.Core/Packing/TokenEstimate.cs", PreviousPath: null, PullFileStatus.Modified, 8, 1, "@@ -1 +1 @@\n+var n = 2;"),
            new("src/Sindri/Aw.Sindri.Core/Graph/Expressions/Tokenizer.cs", PreviousPath: null, PullFileStatus.Modified, 15, 3, "@@ -1 +1 @@\n+var k = 3;"),
            new("src/Sindri/Aw.Sindri.Core/Launches/ModelTokens.cs", PreviousPath: null, PullFileStatus.Modified, 5, 1, "@@ -1 +1 @@\n+var m = 4;"),
            new("src/Sindri/Aw.Sindri.Core/Connections/ConnectionCredentials.cs", PreviousPath: null, PullFileStatus.Modified, 6, 1, "@@ -1 +1 @@\n+cred"),
        ];

        var guide = ReviewGuideBuilder.BuildHeuristic(new ReviewGuideInput("Update token counting", Body: null, files));

        Assert.NotNull(guide);
        foreach (var path in files.Take(4).Select(static f => f.Path))
        {
            var entry = guide.Files.Single(f => string.Equals(f.Path, path, StringComparison.Ordinal));
            Assert.Empty(entry.Risks);
            Assert.Equal(ReviewGuideBuilder.SkimKey, entry.Priority);
        }

        var cred = guide.Files.Single(f => string.Equals(f.Path, "src/Sindri/Aw.Sindri.Core/Connections/ConnectionCredentials.cs", StringComparison.Ordinal));
        Assert.Equal(["auth"], cred.Risks);
        Assert.Equal(ReviewGuideBuilder.MustReviewKey, cred.Priority);
    }

    private static readonly string[] _collapsedPaths = ["assets/logo.png", "go.sum", "web/app.min.js", "src/Api/generated/Client.cs"];

    [Fact]
    public void ApplyToPage_preserves_collapse_globs_when_regrouping_without_custom_groups()
    {
        IReadOnlyList<PullFile> files =
        [
            new("src/Core/Worker.cs", PreviousPath: null, PullFileStatus.Modified, 12, 3, "@@ -1 +1 @@\n+work"),
            new("assets/logo.png", PreviousPath: null, PullFileStatus.Added, 0, 0, Patch: null),
            new("go.sum", PreviousPath: null, PullFileStatus.Modified, 50, 10, "@@ -1 +1 @@\n+sum"),
            new("web/app.min.js", PreviousPath: null, PullFileStatus.Modified, 5, 1, "@@ -1 +1 @@\n+min"),
            new("src/Api/generated/Client.cs", PreviousPath: null, PullFileStatus.Modified, 80, 10, "@@ -1 +1 @@\n+gen"),
        ];
        var guide = ReviewGuideBuilder.BuildHeuristic(new ReviewGuideInput("Add worker and assets", Body: null, files));
        var diff = new ReviewPageDiff(
            "ready",
            Text: null,
            files.Count,
            Capped: false,
            [new ReviewPageGroup("src/Core", Folded: false, [.. files.Select(static f => new ReviewPageFile(f.Path, "modified", PreviousPath: null, Similarity: null, f.Additions, f.Deletions, f.Patch, Omitted: null, Note: null, "https://github.com/a/b/pull/1"))])]);
        var page = new ReviewPageModel(
            new AsOf(1, 1, KnownInstants.Epoch, Rebuilding: false, Stalled: false),
            new ReviewPagePr("a/b", 1, "Add worker and assets", "sam", Yours: false, Draft: false, "open", new ReviewPageHead(new string('a', 40), "aaaaaaa", "feat/x"), "main", "https://github.com/a/b/pull/1", [], PostsFixThreads: false),
            new ReviewPageSettings("default", "default", Pick: null),
            Moving: null,
            Offline: null,
            [],
            [],
            diff);

        var applied = ReviewGuideBuilder.ApplyToPage(page, guide, hasCustomGroups: false, collapseGlobs: ["assets/**", "go.sum", "*.min.js", "**/generated/**"]);

        Assert.All(
            _collapsedPaths,
            collapsedPath =>
            {
                var group = Assert.Single(applied.Diff.Groups, g => g.Files.Any(f => string.Equals(f.Path, collapsedPath, StringComparison.Ordinal)));
                Assert.True(group.Folded, $"{collapsedPath} should stay folded in group '{group.Name}'");
            });
        var workerGroup = Assert.Single(applied.Diff.Groups, g => g.Files.Any(f => string.Equals(f.Path, "src/Core/Worker.cs", StringComparison.Ordinal)));
        Assert.False(workerGroup.Folded);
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
        var classifier = new JevReviewGuideClassifier(() => fake, _ => ValueTask.FromResult<ProvidersConfig?>(null), () => new PassThroughRedactor());

        var guide = await classifier.Classify(new ReviewGuideInput("Tighten token validation", "Details", _files), TestContext.Current.CancellationToken);

        Assert.NotNull(guide);
        Assert.Equal(("jev", JevModel.Id), (guide.Source, guide.Model));
        Assert.Equal(JevModel.Id, classifier.Model);
        Assert.Equal(1, fake.Calls);
        // Mechanical lockfile was excluded from Jev's prompt (3 files x 3 questions = 9 questions).
        Assert.Equal(9, fake.LastRequest!.Questions.Count);
        Assert.Equal("src/Auth/TokenValidator.cs", Assert.Single(guide.Sections[0].Paths));
        Assert.Equal("auth", Assert.Single(guide.Sections[0].Risks));
    }

    [Fact]
    public async Task Jev_classifier_falls_back_to_heuristics_when_jev_is_unavailable_or_throws()
    {
        var unavailable = new FakeBatchClassifier(new ProviderUnavailable("no-api-key"));
        var classifier = new JevReviewGuideClassifier(() => unavailable, _ => ValueTask.FromResult<ProvidersConfig?>(null), () => new PassThroughRedactor());

        var guide = await classifier.Classify(new ReviewGuideInput("Tighten token validation", Body: null, _files), TestContext.Current.CancellationToken);

        Assert.NotNull(guide);
        Assert.Equal("heuristic", guide.Source);
        Assert.Null(guide.Model);

        var throwing = new JevReviewGuideClassifier(
            () => unavailable,
            _ => throw new InvalidOperationException("simulated config read failure"),
            () => new PassThroughRedactor());
        var recovered = await throwing.Classify(new ReviewGuideInput("Tighten token validation", Body: null, _files), TestContext.Current.CancellationToken);

        Assert.NotNull(recovered);
        Assert.Equal("heuristic", recovered.Source);
    }

    [Fact]
    public async Task Jev_classifier_redacts_secrets_straddling_truncation_boundary_and_keeps_surrogate_pairs_intact()
    {
        using var home = new TempHome();
        var catalog = new JudgeCatalog(name => name == "AW_STATE_DIR" ? home.Path : null, new FakeTimeProvider(KnownInstants.Epoch), AwJson.CreateOptions(SindriJsonContext.Default));
        var fake = new FakeBatchClassifier(new ProviderUnavailable("no-api-key"));
        var classifier = new JevReviewGuideClassifier(() => fake, _ => ValueTask.FromResult<ProvidersConfig?>(null), catalog.Redactor);

        // Place a 40-char GitHub token across offset 4,000 in patch and offset 2,000 in body, plus an emoji surrogate pair at index 3,999..4,000 in a second file.
        var secret = "ghp_" + new string('A', 36);
        var patchWithSplitSecret = new string('x', 3_979) + " " + secret + " " + new string('y', 500);
        var bodyWithSplitSecret = new string('b', 1_979) + " " + secret + " " + new string('c', 500);
        var patchWithSurrogate = new string('z', 3_999) + "\U0001F600" + "tail";
        IReadOnlyList<PullFile> files =
        [
            new("src/A.cs", PreviousPath: null, PullFileStatus.Modified, 20, 1, patchWithSplitSecret),
            new("src/B.cs", PreviousPath: null, PullFileStatus.Modified, 10, 1, patchWithSurrogate),
        ];

        _ = await classifier.Classify(new ReviewGuideInput("Title with " + secret, bodyWithSplitSecret, files), TestContext.Current.CancellationToken);

        var stateJson = fake.LastRequest!.State!.ToJsonString();
        Assert.DoesNotContain("ghp_", stateJson, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", stateJson, StringComparison.Ordinal);
        var secondPatch = fake.LastRequest.State!["files"]![1]!["patch"]!.GetValue<string>();
        Assert.DoesNotContain(secondPatch, char.IsHighSurrogate);
    }

    [Fact]
    public async Task JudgeCatalog_reads_existing_judge_config_json_with_sindri_json_context()
    {
        using var home = new TempHome();
        var judgeDir = Path.Combine(home.Path, "judge");
        _ = Directory.CreateDirectory(judgeDir);
        await File.WriteAllTextAsync(
            Path.Combine(judgeDir, "config.json"),
            """{"questions":{},"providers":{"jev":false,"inputCapChars":300000}}""",
            TestContext.Current.CancellationToken);
        var catalog = new JudgeCatalog(name => name == "AW_STATE_DIR" ? home.Path : null, new FakeTimeProvider(KnownInstants.Epoch), AwJson.CreateOptions(SindriJsonContext.Default));

        var providers = await catalog.Providers(TestContext.Current.CancellationToken);

        Assert.NotNull(providers);
        Assert.False(providers.Jev);
        Assert.Equal(300_000, providers.InputCapChars);
    }

    private sealed class PassThroughRedactor : IInputRedactor
    {
        public JsonNode? Redact(JsonNode? input) => input?.DeepClone();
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
