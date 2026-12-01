namespace Aw.Sindri.Core.Graph.Diff;

/// <summary>One setting of a step that differs between two revisions.</summary>
/// <param name="Field">The key in the step, such as 'cron'.</param>
/// <param name="Caption">What the editor calls it ('Runs at'); the key when the editor has no caption.</param>
/// <param name="Old">The value in the older revision as text (a string as itself, anything else as JSON), or null when the older revision has none.</param>
/// <param name="New">The value in the newer revision as text, or null when the newer revision has none.</param>
public sealed record DiffField(string Field, string Caption, string? Old, string? New);
