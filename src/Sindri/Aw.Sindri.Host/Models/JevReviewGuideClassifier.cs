using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Judge.Core.Batching;
using Aw.Judge.Core.Config;
using Aw.Judge.Core.Evaluation;
using Aw.Judge.Core.Ports;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Host.Models;

/// <summary>
/// Classifies a PR's changed files into importance-ordered review sections using TypeSafe Jev 1.16 (<see cref="IBatchClassifier"/>)
/// in one batched call (pay for PR state once at $0.021/1M input tokens, $0 output), falling back to deterministic heuristics when
/// Jev has no key, is disabled, or cannot be reached.
/// </summary>
/// <param name="classifier">Judge's batched Jev classifier (built on first use).</param>
/// <param name="providers">Reads Judge's providers config.</param>
/// <param name="redactor">Redacts titles, bodies, and patches before any length trimming.</param>
internal sealed class JevReviewGuideClassifier(Func<IBatchClassifier> classifier, Func<CancellationToken, ValueTask<ProvidersConfig?>> providers, Func<IInputRedactor> redactor) : IReviewGuideClassifier
{
    private const int MaxFilesToAsk = 40;
    private const int PatchSnippetChars = 4_000;
    private const int BodySnippetChars = 2_000;
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(15);

    public string? Model => JevModel.Id;

    private static readonly IReadOnlyList<string> _importanceLevels =
    [
        "Mechanical, generated, docs, lockfile, or pure rename that can be skipped",
        "Tests, fixtures, or trivial boilerplate that can be skimmed last",
        "Moderate UI, wiring, or configuration change worth a look",
        "Critical core logic, state transition, schema/migration, auth/security, or public API contract change that must be reviewed carefully",
    ];

    private static readonly IReadOnlyDictionary<string, string> _roleCriteria = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["logic"] = "Core business logic, algorithms, state machines, or control flow",
        ["data"] = "Database schema, migrations, queries, storage, or serialization",
        ["contract"] = "Public API surface, interfaces, schemas, or wire formats",
        ["ui"] = "UI views, styling, layout, or presentation wiring",
        ["tests"] = "Automated tests, fixtures, mocks, or test harnesses",
        ["config"] = "Build, CI, dependencies, or configuration",
        ["mechanical"] = "Generated code, lockfiles, docs, formatting, or pure renames",
    };

    private static readonly IReadOnlyDictionary<string, string> _riskCriteria = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["none"] = "No elevated review risk",
        ["auth"] = "Touches authentication, authorization, permissions, secrets, or access control",
        ["schema"] = "Touches database schema, migrations, persistence format, or data loss risk",
        ["concurrency"] = "Touches locking, async coordination, retries, caching, or race-prone state",
        ["contract"] = "Changes external API, CLI, event, or cross-service contract",
        ["errorHandling"] = "Changes failure paths, fallbacks, timeouts, or silent error swallowing",
    };

    public async ValueTask<ReviewGuide?> Classify(ReviewGuideInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Files.Count == 0)
        {
            return null;
        }

        var candidates = SelectCandidates(input.Files);
        if (candidates.Count == 0)
        {
            return ReviewGuideBuilder.BuildHeuristic(input);
        }

        try
        {
            var config = await providers(cancellationToken).ConfigureAwait(false);
            var effectiveConfig = (config ?? new ProvidersConfig()) with { InputCapChars = ProvidersConfig.MaxInputCapChars };
            var request = BuildBatch(input, candidates, redactor());
            var result = await classifier().Classify(request, effectiveConfig, allowed: null, cancellationToken).ConfigureAwait(false);
            if (result is not BatchDecided decided || decided.Answers.Count == 0)
            {
                return ReviewGuideBuilder.BuildHeuristic(input);
            }

            var scored = ParseAnswers(candidates, decided.Answers);
            return scored.Count == 0
                ? ReviewGuideBuilder.BuildHeuristic(input)
                : ReviewGuideBuilder.FromScores(input, scored, JevModel.Id);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return ReviewGuideBuilder.BuildHeuristic(input);
        }
    }

    private static List<PullFile> SelectCandidates(IReadOnlyList<PullFile> files) =>
        [.. files.Where(static f => !ReviewGuideBuilder.IsMechanical(f)).OrderByDescending(static f => f.Additions + f.Deletions).Take(MaxFilesToAsk)];

    private static BatchRequest BuildBatch(ReviewGuideInput input, List<PullFile> candidates, IInputRedactor activeRedactor)
    {
        var filesArray = new JsonArray();
        var questions = new List<BatchQuestion>(candidates.Count * 3);
        for (var i = 0; i < candidates.Count; i++)
        {
            var file = candidates[i];
            var idx = i.ToString(CultureInfo.InvariantCulture);
            JsonNode fileNode = new JsonObject
            {
                ["index"] = i,
                ["path"] = file.Path,
                ["status"] = file.Status.ToString(),
                ["additions"] = file.Additions,
                ["deletions"] = file.Deletions,
                ["patch"] = RedactAndTrim(activeRedactor, file.Patch, PatchSnippetChars),
            };
            filesArray.Add(fileNode);
            questions.Add(new ScoreBatchQuestion("imp:" + idx, $"Rate how important it is for a human reviewer to carefully inspect file [{idx}] ({file.Path}).", _importanceLevels));
            questions.Add(new ChoiceBatchQuestion("role:" + idx, $"Classify the primary role of file [{idx}] ({file.Path}).", _roleCriteria));
            questions.Add(new ChoiceBatchQuestion("risk:" + idx, $"Identify the highest review risk in file [{idx}] ({file.Path}), if any.", _riskCriteria));
        }

        var state = new JsonObject
        {
            ["title"] = RedactText(activeRedactor, input.Title),
            ["body"] = RedactAndTrim(activeRedactor, input.Body, BodySnippetChars),
            ["files"] = filesArray,
        };
        return new BatchRequest(state, questions, _budget);
    }

    private static Dictionary<string, ReviewGuideFile> ParseAnswers(List<PullFile> candidates, IReadOnlyDictionary<string, BatchAnswer> answers)
    {
        var scored = new Dictionary<string, ReviewGuideFile>(StringComparer.Ordinal);
        for (var i = 0; i < candidates.Count; i++)
        {
            var idx = i.ToString(CultureInfo.InvariantCulture);
            if (answers.GetValueOrDefault("imp:" + idx) is not ScoreBatchAnswer imp)
            {
                continue;
            }

            var role = answers.GetValueOrDefault("role:" + idx) is ChoiceBatchAnswer rolePick ? rolePick.Choice : "logic";
            string[] risks = answers.GetValueOrDefault("risk:" + idx) is ChoiceBatchAnswer { Choice: not "none", Confidence: >= 0.55 } riskPick
                ? [riskPick.Choice]
                : [];
            var priority = ReviewGuideBuilder.BucketFor(imp.Score, role);
            scored[candidates[i].Path] = new ReviewGuideFile(candidates[i].Path, priority, Math.Round(imp.Score, 2, MidpointRounding.AwayFromZero), role, risks);
        }

        return scored;
    }

    private static string? RedactText(IInputRedactor activeRedactor, string? text) =>
        text is null ? null : activeRedactor.Redact(JsonValue.Create(text))?.GetValue<string>() ?? string.Empty;

    private static string? RedactAndTrim(IInputRedactor activeRedactor, string? text, int limit) =>
        RedactText(activeRedactor, text) is { } clean ? InputCap.Truncate(clean, limit) : null;
}
