namespace Aw.Sindri.Ui.Platform;

/// <summary>One custom button of the review bar (#5525 R3), kept with the viewer's UI preferences.</summary>
/// <param name="Label">The button's words (1 to 40 characters).</param>
/// <param name="Kind"><see cref="Shell"/>: Sindri runs the command in a shell. <see cref="Workflow"/>: Sindri starts the workflow whose slug is the command.</param>
/// <param name="Command">The shell command, or the workflow slug. {url}, {number}, {repo}, {head} and {base} become the PR's values.</param>
internal sealed record ReviewActionPref(string Label, string Kind, string Command)
{
    /// <summary>The command runs in a shell, through Sindri's API.</summary>
    internal const string Shell = "shell";

    /// <summary>The command is a workflow slug; the PR's values go to its manual trigger.</summary>
    internal const string Workflow = "workflow";

    /// <summary>The longest label.</summary>
    internal const int MaxLabel = 40;

    /// <summary>The longest command (the API takes 2,000).</summary>
    internal const int MaxCommand = 2000;

    /// <summary>True when the action has words, a known kind and a command.</summary>
    internal bool IsValid => !string.IsNullOrWhiteSpace(Label) && Label.Length <= MaxLabel && (string.Equals(Kind, Shell, StringComparison.Ordinal) || string.Equals(Kind, Workflow, StringComparison.Ordinal)) && !string.IsNullOrWhiteSpace(Command) && Command.Length <= MaxCommand;
}
