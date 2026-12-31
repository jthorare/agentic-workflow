using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;

namespace Aw.Workshop.Core;

/// <summary>The checked steps of a workshop file, and the hash an approval belongs to: it covers every field of every step and the settings files, so any change of these gives another one and a change of the file's layout doesn't.</summary>
public sealed class WorkshopPlan
{
    /// <summary>Where the file is in a worktree.</summary>
    public const string RelativePath = ".agentic-workflow/workshop.json";

    /// <summary>The most steps a file may have.</summary>
    internal const int MaxSteps = 20;

    private WorkshopPlan(IReadOnlyList<WorkshopStep> steps, IReadOnlyList<WorkshopSettingsFile> settings)
    {
        Steps = steps;
        SettingsFiles = [.. steps.Select(static s => s.Settings).OfType<string>().Distinct(StringComparer.Ordinal).Select(path => settings.FirstOrDefault(f => Same(f.Path, path)) ?? WorkshopSettingsFile.Missing(path))];
        Hash = HashOf(steps, SettingsFiles);
    }

    /// <summary>Gets the steps, in the order they start.</summary>
    public IReadOnlyList<WorkshopStep> Steps { get; }

    /// <summary>Gets the settings files that the steps name.</summary>
    public IReadOnlyList<WorkshopSettingsFile> SettingsFiles { get; }

    /// <summary>Gets the SHA-256 of the steps and the settings files, in lower-case hex.</summary>
    public string Hash { get; }

    /// <summary>Checks the steps.</summary>
    /// <param name="steps">The steps as the file has them.</param>
    /// <param name="settings">The settings files that were read; one that a step names and that isn't here counts as missing.</param>
    /// <returns>The plan, or SND-WORKSHOP-002 with the first rule a step breaks.</returns>
    public static Result<WorkshopPlan> Create(IReadOnlyList<WorkshopStep> steps, IReadOnlyList<WorkshopSettingsFile>? settings = null)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Count is 0 or > MaxSteps)
        {
            return WorkshopErrors.WorkshopFileInvalid.With(string.Create(CultureInfo.InvariantCulture, $"a workshop file has 1 to {MaxSteps} steps"));
        }

        if (DuplicateName(steps) is { } duplicate)
        {
            return duplicate;
        }

        var sorted = WorkshopStepOrder.Sort(steps);
        if (sorted.IsError)
        {
            return sorted.Error;
        }

        if (ValidateSteps(sorted.Value) is { } problem)
        {
            return problem;
        }

        var serverCount = sorted.Value.Count(static s => s.Kind == WorkshopStepKind.Server);
        var appCount = sorted.Value.Count(static s => s.Kind == WorkshopStepKind.App);
        return Opening(sorted.Value, settings ?? [], serverCount, appCount);
    }

    private static Error? DuplicateName(IReadOnlyList<WorkshopStep> steps)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var step in steps)
        {
            if (!names.Add(step.Name))
            {
                return WorkshopErrors.WorkshopFileInvalid.With($"step '{WorkshopStepRules.Printable(step.Name)}' has the name of an earlier step");
            }
        }

        return null;
    }

    private static Error? ValidateSteps(IReadOnlyList<WorkshopStep> steps)
    {
        var servers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var step in steps)
        {
            if (WorkshopStepRules.Problem(step, servers) is { } problem)
            {
                return WorkshopErrors.WorkshopFileInvalid.With($"step '{WorkshopStepRules.Printable(step.Name)}' {problem}");
            }

            if (WorkshopStepRules.NeedsPort(step))
            {
                _ = servers.Add(step.Name);
            }
        }

        return null;
    }

    // One server's page opens. With one server and no native app there is no choice, so the file needn't say it.
    private static Result<WorkshopPlan> Opening(IReadOnlyList<WorkshopStep> steps, IReadOnlyList<WorkshopSettingsFile> settings, int servers, int apps)
    {
        var open = steps.Count(static s => s.Open);
        if (apps > 0)
        {
            return open <= 1
                ? new WorkshopPlan([.. steps], settings)
                : WorkshopErrors.WorkshopFileInvalid.With("at most one server has \"open\": true, the one whose page opens");
        }

        return (servers, open) switch
        {
            (0, _) => WorkshopErrors.WorkshopFileInvalid.With("a workshop file needs a server: the one whose page opens"),
            (1, _) => new WorkshopPlan([.. steps.Select(static s => s with { Open = s.Kind == WorkshopStepKind.Server })], settings),
            (_, 1) => new WorkshopPlan([.. steps], settings),
            _ => WorkshopErrors.WorkshopFileInvalid.With("exactly one server has \"open\": true, the one whose page opens"),
        };
    }

    /// <summary>The settings file of a step.</summary>
    /// <param name="step">The step.</param>
    /// <returns>The file, or null for a step that names none.</returns>
    public WorkshopSettingsFile? SettingsOf(WorkshopStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return SettingsFiles.FirstOrDefault(f => Same(f.Path, step.Settings));
    }

    private static bool Same(string one, string? other) => string.Equals(one, other, StringComparison.Ordinal);

    /// <summary>The hash of the steps and their settings files.</summary>
    /// <param name="steps">The steps.</param>
    /// <param name="settings">The files.</param>
    /// <returns>SHA-256 in lower-case hex.</returns>
    internal static string HashOf(IReadOnlyList<WorkshopStep> steps, IReadOnlyList<WorkshopSettingsFile> settings)
    {
        var text = new StringBuilder("workshop-1\n");
        IEnumerable<string?[]> parts =
            [.. steps.Select(static s => (string?[])[s.Name, s.Kind.ToString(), s.Dir, s.Ready, s.Settings, s.Open ? "open" : null, .. s.Run]), .. settings.Select(static f => (string?[])["settings", f.Path, f.Hash]), .. ExtraParts(steps)];
        foreach (var fields in parts)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{fields.Length}\n");
            foreach (var field in fields)
            {
                // why: the length goes first, so two different lists of words never write the same text
                _ = field is null ? text.Append("-\n") : text.Append(CultureInfo.InvariantCulture, $"{field.Length}:{field}\n");
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static IEnumerable<string?[]> ExtraParts(IReadOnlyList<WorkshopStep> steps)
    {
        foreach (var step in steps)
        {
            if (step.Env is { Count: > 0 } env)
            {
                yield return ["env", step.Name, .. env.OrderBy(static p => p.Key, StringComparer.Ordinal).SelectMany(static p => new string?[] { p.Key, p.Value })];
            }

            if (step.DependsOn is { Count: > 0 } deps)
            {
                yield return ["depends_on", step.Name, .. deps];
            }

            if (step.ReadyTimeout is { } timeout)
            {
                yield return ["ready_timeout", step.Name, timeout.Ticks.ToString(CultureInfo.InvariantCulture)];
            }
        }
    }
}
