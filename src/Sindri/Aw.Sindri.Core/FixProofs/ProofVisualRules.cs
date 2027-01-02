using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Kernel;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Reads and judges the screens a pack reports.</summary>
public static partial class ProofVisualRules
{
    /// <summary>The most screens in one proof.</summary>
    public const int MaxVisuals = 8;

    private const string LooksRight = "looks-right";

    private const string Unchecked = "unchecked";

    private static readonly string[] _verdicts = ["unchanged", LooksRight, "looks-off", "sloppy", Unchecked];

    /// <summary>Whether a screen's name can name a file.</summary>
    /// <param name="key">The name.</param>
    /// <returns>True for 1 to 80 lower-case letters, digits, '.', '_' and '-', the first a letter or digit.</returns>
    public static bool IsKey(string? key) => key is not null && Key.IsMatch(key);

    /// <summary>The one folder name of a repository.</summary>
    /// <param name="repo">The repository, as 'owner/name'.</param>
    /// <returns>'owner--name', or null for anything else.</returns>
    public static string? RepoSlug(string? repo) =>
        repo?.ToLowerInvariant().Split('/') is [{ } owner, { } name] && Segment.IsMatch(owner) && Segment.IsMatch(name) ? owner + "--" + name : null;

    /// <summary>Whether a person has to look: the screen changed, or is new, and only a program said that it looks right.</summary>
    /// <param name="visual">The screen.</param>
    /// <returns>True when a person has to look.</returns>
    public static bool NeedsEyes(ProofVisualReport visual) =>
        visual is { DiffScore: null or > 0 } && Said(visual, LooksRight);

    /// <summary>Why the screens don't pass.</summary>
    /// <param name="visuals">The screens.</param>
    /// <returns>SND-PROOF-011 when one was not judged, SND-PROOF-009 when one is wrong, or null.</returns>
    public static Error? Problem(IReadOnlyList<ProofVisualReport> visuals)
    {
        ArgumentNullException.ThrowIfNull(visuals);
        return visuals.FirstOrDefault(static v => Said(v, Unchecked)) is { } open
                ? SindriErrors.ProofToolError.With($"Nothing judged the screen '{open.BaselineKey}'")
            : visuals.FirstOrDefault(static v => v.PageLintCount > 0) is { } faulty
                ? SindriErrors.ProofCommandFailed.With($"The screen '{faulty.BaselineKey}' has layout faults")
            : visuals.FirstOrDefault(static v => Said(v, "looks-off") || Said(v, "sloppy")) is { } wrong
                ? SindriErrors.ProofCommandFailed.With($"The screen '{wrong.BaselineKey}' is judged {wrong.JudgeVerdict}")
            : null;
    }

    private static bool Said(ProofVisualReport visual, string verdict) => string.Equals(visual.JudgeVerdict, verdict, StringComparison.Ordinal);

    /// <summary>Reads a pack's 'visuals', or its one 'visual'.</summary>
    /// <param name="root">The pack.</param>
    /// <returns>The screens, none for a pack without them, or SND-PROOF-008.</returns>
    public static Result<IReadOnlyList<ProofVisualReport>> Read(JsonElement root)
    {
        var listed = root.TryGetProperty("visuals", out var many);
        if (!listed && !root.TryGetProperty("visual", out many))
        {
            return Results.Success<IReadOnlyList<ProofVisualReport>>([]);
        }

        if (listed && many.ValueKind != JsonValueKind.Array)
        {
            return Bad();
        }

        return All(listed ? [.. many.EnumerateArray()] : [many]);
    }

    private static Result<IReadOnlyList<ProofVisualReport>> All(JsonElement[] elements)
    {
        List<ProofVisualReport> visuals = [];
        foreach (var element in elements)
        {
            if (One(element) is not { } visual || visuals.Count == MaxVisuals || visuals.Exists(v => v.BaselineKey == visual.BaselineKey))
            {
                return Bad();
            }

            visuals.Add(visual);
        }

        return visuals.Count == 0 ? Bad() : Results.Success<IReadOnlyList<ProofVisualReport>>(visuals);
    }

    private static ProofVisualReport? One(JsonElement element) =>
        element.ValueKind == JsonValueKind.Object
        && Text(element, "baselineKey") is { } key && IsKey(key)
        && Text(element, "judgeVerdict") is { } verdict && _verdicts.Contains(verdict, StringComparer.Ordinal)
        && Faults(element) is { } faults
        && Score(element, out var score)
            ? new ProofVisualReport(key, score, faults, verdict)
            : null;

    private static int? Faults(JsonElement element) =>
        element.TryGetProperty("pageLintCount", out var lint) && lint.ValueKind == JsonValueKind.Number && lint.TryGetInt32(out var count) && count >= 0
            ? count
            : null;

    private static bool Score(JsonElement element, out double? score)
    {
        score = null;
        if (!element.TryGetProperty("diffScore", out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number) || number is not (>= 0 and <= 1))
        {
            return false;
        }

        score = number;
        return true;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static Error Bad() => SindriErrors.ProofOutcomeMissing.With(
        "The pack's 'visuals' can't be read: 1 to 8 screens, each with a baselineKey of its own, "
            + "a diffScore from 0 to 1 or null, a pageLintCount and a judgeVerdict");

    [GeneratedRegex(@"^[a-z0-9][a-z0-9._-]{0,79}\z", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Key { get; }

    [GeneratedRegex(@"^[a-z0-9][a-z0-9._-]{0,99}\z", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Segment { get; }
}
