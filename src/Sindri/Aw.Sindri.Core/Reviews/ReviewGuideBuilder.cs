using System.Globalization;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Core.Reviews;

/// <summary>Pure builder for <see cref="ReviewGuide"/>: deterministic heuristics, assembly from Jev scores, and re-grouping a page's diff by importance.</summary>
public static class ReviewGuideBuilder
{
    /// <summary>Section key for high-priority changes that need careful review.</summary>
    public const string MustReviewKey = "mustReview";

    /// <summary>Section key for moderate changes worth a quick scan.</summary>
    public const string SkimKey = "skim";

    /// <summary>Section key for tests and fixtures.</summary>
    public const string TestsKey = "tests";

    /// <summary>Section key for generated, lockfile, docs, or mechanical changes.</summary>
    public const string LowKey = "low";

    private static readonly string[] _sectionOrder = [MustReviewKey, SkimKey, TestsKey, LowKey];
    private static readonly string[] _mechanicalSuffixes = [".lock", "packages.lock.json", "package-lock.json", "pnpm-lock.yaml", "go.sum", ".min.js", ".snap", ".generated.cs", ".g.cs", ".md"];
    private static readonly string[] _testMarkers = ["/__tests__/", ".test.", ".spec."];

    /// <summary>True when a file is mechanical/lockfile/binary noise that needs no model call.</summary>
    /// <param name="file">The changed file.</param>
    /// <returns>True when it should be pre-classified as low priority.</returns>
    public static bool IsMechanical(PullFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var path = file.Path;
        if (file.Status == PullFileStatus.Renamed && file.Additions == 0 && file.Deletions == 0)
        {
            return true;
        }

        return _mechanicalSuffixes.Any(s => path.EndsWith(s, StringComparison.OrdinalIgnoreCase))
            || path.Contains("/generated/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("generated/", StringComparison.OrdinalIgnoreCase)
            || (path.Contains("/migrations/", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Builds a review guide from deterministic path and diff-size heuristics (fallback when Jev is unavailable).</summary>
    /// <param name="input">The PR input.</param>
    /// <returns>The heuristic review guide, or null when there are no files.</returns>
    public static ReviewGuide? BuildHeuristic(ReviewGuideInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Files.Count == 0)
        {
            return null;
        }

        var files = input.Files.Select(ClassifyHeuristic).ToList();
        return Assemble("heuristic", model: null, input.Files, files);
    }

    /// <summary>Builds a review guide from Jev's scored file classifications.</summary>
    /// <param name="input">The PR input.</param>
    /// <param name="scored">Scored file classifications (any missing file falls back to heuristics).</param>
    /// <param name="model">The Jev model id that produced the scores.</param>
    /// <returns>The Jev review guide, or null when there are no files.</returns>
    public static ReviewGuide? FromScores(ReviewGuideInput input, IReadOnlyDictionary<string, ReviewGuideFile> scored, string model)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(scored);
        if (input.Files.Count == 0)
        {
            return null;
        }

        var files = input.Files.Select(f => scored.TryGetValue(f.Path, out var picked) ? picked : ClassifyHeuristic(f)).ToList();
        return Assemble("jev", model, input.Files, files);
    }

    /// <summary>Attaches <paramref name="guide"/> to <paramref name="page"/> and, when no custom project diff groups are configured, orders the diff by the guide's sections while preserving collapsed files.</summary>
    /// <param name="page">The built review page.</param>
    /// <param name="guide">The review guide, or null.</param>
    /// <param name="hasCustomGroups">True when the project's review settings declare explicit diff groups.</param>
    /// <param name="collapseGlobs">Optional project collapse globs; files matching them never unfold.</param>
    /// <returns>The updated page.</returns>
    public static ReviewPageModel ApplyToPage(ReviewPageModel page, ReviewGuide? guide, bool hasCustomGroups, IReadOnlyList<string>? collapseGlobs = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (guide is null)
        {
            return page;
        }

        var diff = hasCustomGroups || !string.Equals(page.Diff.State, "ready", StringComparison.Ordinal)
            ? page.Diff
            : RegroupDiff(page.Diff, guide, collapseGlobs);
        return page with { Diff = diff, Guide = guide };
    }

    /// <summary>Maps a Jev score (0 to 3) and role to a section key.</summary>
    /// <param name="score">Numeric importance score from Jev.</param>
    /// <param name="role">File role from Jev.</param>
    /// <returns>The section key.</returns>
    public static string BucketFor(double score, string role) => role switch
    {
        "mechanical" => LowKey,
        "tests" when score < 2.2 => TestsKey,
        _ when score >= 2.1 => MustReviewKey,
        _ when score >= 1.1 => SkimKey,
        _ => LowKey,
    };

    private static ReviewGuideFile ClassifyHeuristic(PullFile file)
    {
        if (IsMechanical(file))
        {
            return new ReviewGuideFile(file.Path, LowKey, 0.2, "mechanical", []);
        }

        if (IsTestPath(file.Path))
        {
            return new ReviewGuideFile(file.Path, TestsKey, 1.0, "tests", []);
        }

        var risks = HeuristicRisks(file);
        var role = HeuristicRole(file.Path);
        var high = risks.Count > 0 || string.Equals(role, "data", StringComparison.Ordinal) || string.Equals(role, "contract", StringComparison.Ordinal) || file.Additions + file.Deletions >= 60;
        var priority = high ? MustReviewKey : SkimKey;
        var score = high ? (risks.Count > 0 ? 2.8 : 2.3) : 1.5;
        return new ReviewGuideFile(file.Path, priority, score, role, risks);
    }

    private static ReviewGuide Assemble(string source, string? model, IReadOnlyList<PullFile> rawFiles, IReadOnlyList<ReviewGuideFile> classified)
    {
        var byPath = rawFiles.ToDictionary(static f => f.Path, StringComparer.Ordinal);
        var ordered = classified.OrderByDescending(static f => f.Score).ThenBy(static f => f.Path, StringComparer.Ordinal).ToList();
        var sections = new List<ReviewGuideSection>();
        foreach (var key in _sectionOrder)
        {
            var members = ordered.Where(f => string.Equals(f.Priority, key, StringComparison.Ordinal)).ToList();
            if (members.Count == 0)
            {
                continue;
            }

            var adds = members.Sum(m => byPath.TryGetValue(m.Path, out var f) ? f.Additions : 0);
            var dels = members.Sum(m => byPath.TryGetValue(m.Path, out var f) ? f.Deletions : 0);
            var risks = members.SelectMany(static m => m.Risks).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            var summary = SectionSummary(members.Count, adds, dels, risks);
            var folded = string.Equals(key, TestsKey, StringComparison.Ordinal) || string.Equals(key, LowKey, StringComparison.Ordinal);
            sections.Add(new ReviewGuideSection(key, SectionTitle(key), PriorityTier(key), summary, folded, [.. members.Select(static m => m.Path)], risks));
        }

        return new ReviewGuide(source, model, sections, ordered);
    }

    private static ReviewPageDiff RegroupDiff(ReviewPageDiff diff, ReviewGuide guide, IReadOnlyList<string>? collapseGlobs)
    {
        var files = diff.Groups.SelectMany(static g => g.Files).ToDictionary(static f => f.Path, StringComparer.Ordinal);
        var originallyFolded = diff.Groups.Where(static g => g.Folded).SelectMany(static g => g.Files).Select(static f => f.Path).ToHashSet(StringComparer.Ordinal);
        bool IsCollapsed(string path) => collapseGlobs is { Count: > 0 } ? collapseGlobs.Any(c => ScopeGlobs.Allows([c], path)) : originallyFolded.Contains(path);
        var placed = new HashSet<string>(StringComparer.Ordinal);
        var groups = new List<ReviewPageGroup>();
        var deferredCollapsed = new List<ReviewPageFile>();
        foreach (var section in guide.Sections)
        {
            var items = section.Paths.Where(p => files.ContainsKey(p) && placed.Add(p)).Select(p => files[p]).ToList();
            AddSectionGroup(groups, deferredCollapsed, section, items, IsCollapsed);
        }

        AddLeftover(groups, deferredCollapsed, diff.Groups.SelectMany(static g => g.Files).Where(f => placed.Add(f.Path)), IsCollapsed);
        AppendCollapsed(groups, deferredCollapsed);
        return diff with { Groups = groups };
    }

    private static void AddSectionGroup(List<ReviewPageGroup> groups, List<ReviewPageFile> deferredCollapsed, ReviewGuideSection section, List<ReviewPageFile> items, Func<string, bool> isCollapsed)
    {
        if (items.Count == 0)
        {
            return;
        }

        if (section.Folded)
        {
            groups.Add(new ReviewPageGroup(section.Title, Folded: true, items));
            return;
        }

        var kept = items.Where(f => !isCollapsed(f.Path)).ToList();
        var collapsed = items.Where(f => isCollapsed(f.Path)).ToList();
        if (kept.Count == 0)
        {
            groups.Add(new ReviewPageGroup(section.Title, Folded: true, collapsed));
            return;
        }

        groups.Add(new ReviewPageGroup(section.Title, Folded: false, kept));
        deferredCollapsed.AddRange(collapsed);
    }

    private static void AddLeftover(List<ReviewPageGroup> groups, List<ReviewPageFile> deferredCollapsed, IEnumerable<ReviewPageFile> leftover, Func<string, bool> isCollapsed)
    {
        var kept = new List<ReviewPageFile>();
        foreach (var file in leftover)
        {
            (isCollapsed(file.Path) ? deferredCollapsed : kept).Add(file);
        }

        if (kept.Count > 0)
        {
            groups.Add(new ReviewPageGroup("Other", Folded: false, kept));
        }
    }

    private static void AppendCollapsed(List<ReviewPageGroup> groups, List<ReviewPageFile> deferredCollapsed)
    {
        if (deferredCollapsed.Count == 0)
        {
            return;
        }

        var lowIndex = groups.FindIndex(static g => g.Folded && string.Equals(g.Name, "Low priority", StringComparison.Ordinal));
        if (lowIndex >= 0)
        {
            groups[lowIndex] = groups[lowIndex] with { Files = [.. groups[lowIndex].Files, .. deferredCollapsed] };
            return;
        }

        groups.Add(new ReviewPageGroup("Collapsed", Folded: true, deferredCollapsed));
    }

    private static string SectionTitle(string key) => key switch
    {
        MustReviewKey => "Must review",
        SkimKey => "Worth a look",
        TestsKey => "Tests & verification",
        _ => "Low priority",
    };

    private static string PriorityTier(string key) => key switch
    {
        MustReviewKey => MustReviewKey,
        SkimKey => SkimKey,
        _ => LowKey,
    };

    private static string SectionSummary(int count, int adds, int dels, List<string> risks)
    {
        var baseText = string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "file" : "files")} · +{adds} -{dels}");
        return risks.Count == 0 ? baseText : baseText + " · " + string.Join(", ", risks);
    }

    private static bool IsTestPath(string path) =>
        path.StartsWith("tests/", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith("Tests.cs", StringComparison.OrdinalIgnoreCase)
        || _testMarkers.Any(m => path.Contains(m, StringComparison.OrdinalIgnoreCase));

    private static string HeuristicRole(string path) =>
        HasAny(path, _dataMarkers) ? "data"
        : HasAny(path, _contractMarkers) ? "contract"
        : HasAny(path, _uiMarkers) ? "ui"
        : HasAny(path, _configMarkers) ? "config"
        : "logic";

    private static readonly string[] _dataMarkers = ["migration", ".sql"];
    private static readonly string[] _contractMarkers = ["PublicAPI", "schema", "/contracts/"];
    private static readonly string[] _uiMarkers = [".axaml", ".tsx", ".jsx"];
    private static readonly string[] _configMarkers = [".yaml", ".yml", ".json"];
    private static readonly string[] _authMarkers = ["auth", "jwt", "credential", "secret", "permission", "rbac", "security"];

    private static bool HasAny(string path, string[] markers) =>
        markers.Any(m => path.Contains(m, StringComparison.OrdinalIgnoreCase));

    private static List<string> HeuristicRisks(PullFile file)
    {
        List<string> risks = [];
        if (HasAny(file.Path, _authMarkers))
        {
            risks.Add("auth");
        }

        if (HasAny(file.Path, _dataMarkers))
        {
            risks.Add("schema");
        }

        if (HasAny(file.Path, _contractMarkers))
        {
            risks.Add("contract");
        }

        return risks;
    }
}
