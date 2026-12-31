using Aw.Sindri.Contracts.Workshop;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>Writes the steps of a workshop file for a person who has to approve them.</summary>
internal static class TrySteps
{
    private const string Plain = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789{}:./-_=@,+%";

    /// <summary>Everything a step does, so no part of it is hidden.</summary>
    /// <param name="step">The step.</param>
    /// <returns>The command and where it runs.</returns>
    internal static string Line(WorkshopStepView step)
    {
        var line = string.Join(' ', step.Run.Select(Word));
        line += step.Dir is { } dir ? Labels.TryInFolder(Word(dir)) : string.Empty;
        line += step.Settings is { } settings ? Labels.TryReads(Word(settings)) : string.Empty;
        line += step.Env is { Count: > 0 } env
            ? Labels.TryEnv(string.Join(", ", env.OrderBy(static p => p.Key, StringComparer.Ordinal).Select(static p => p.Key + "=" + Word(p.Value))))
            : string.Empty;
        line += step.DependsOn is { Count: > 0 } deps ? Labels.TryAfter(string.Join(", ", deps)) : string.Empty;
        line += step.Ready is { } ready ? Labels.TryReadyAt(Word(ready)) : string.Empty;
        return step.Open ? line + Labels.TryOpens : line;
    }

    /// <summary>The steps as rows, with the names a settings file sets; its values are never known here.</summary>
    /// <param name="steps">The steps.</param>
    /// <param name="files">The settings files the steps name.</param>
    /// <returns>One row for each.</returns>
    internal static IReadOnlyList<TryStepRow> Rows(IReadOnlyList<WorkshopStepView> steps, IReadOnlyList<WorkshopSettingsFileView> files) =>
        [.. steps.Select((step, at) => new TryStepRow(Labels.TryStepName(at + 1, step.Name), Line(step) + Sets(step, files)))];

    /// <summary>What differs from the steps approved before; empty when the server said nothing about them.</summary>
    /// <param name="before">The steps approved before.</param>
    /// <param name="now">The steps in the file.</param>
    /// <returns>One sentence for each difference.</returns>
    internal static IReadOnlyList<string> Changes(IReadOnlyList<WorkshopStepView>? before, IReadOnlyList<WorkshopStepView> now)
    {
        if (before is null)
        {
            return [];
        }

        var old = before.ToDictionary(static s => s.Name, Line, StringComparer.Ordinal);
        var changes = new List<string>();
        foreach (var step in now)
        {
            if (!old.Remove(step.Name, out var was))
            {
                changes.Add(Labels.TryStepNew(step.Name));
            }
            else if (!string.Equals(was, Line(step), StringComparison.Ordinal))
            {
                changes.Add(Labels.TryStepChanged(step.Name, was));
            }
        }

        changes.AddRange(before.Where(s => old.ContainsKey(s.Name)).Select(static s => Labels.TryStepGone(s.Name)));
        if (changes.Count == 0)
        {
            // the same steps: they moved, or a settings file they read changed
            var moved = !before.Select(static s => s.Name).SequenceEqual(now.Select(static s => s.Name), StringComparer.Ordinal);
            changes.Add(moved ? Labels.TryStepOrder : Labels.TrySettingsChanged);
        }

        return changes;
    }

    private static string Sets(WorkshopStepView step, IReadOnlyList<WorkshopSettingsFileView> files) =>
        files.FirstOrDefault(f => string.Equals(f.Path, step.Settings, StringComparison.Ordinal)) switch
        {
            null => string.Empty,
            { Found: false } => Labels.TryFileMissing,
            { Names.Count: > 0 } file => Labels.TrySets(string.Join(", ", file.Names)),
            _ => string.Empty,
        };

    // a word with a space or a quote is quoted, so two different lists of words never read the same
    private static string Word(string word) =>
        word.Length > 0 && word.All(static c => Plain.Contains(c, StringComparison.Ordinal)) ? word : "'" + word.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
}
