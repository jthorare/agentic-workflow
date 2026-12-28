namespace Aw.Sindri.Ui.Platform;

internal sealed partial record UiPreferences
{
    /// <summary>The agents that ended together and that the person said "Not now" to, by their time (issue 7063); null for none.</summary>
    public string? EndedTogetherDismissed { get; init; }
}
