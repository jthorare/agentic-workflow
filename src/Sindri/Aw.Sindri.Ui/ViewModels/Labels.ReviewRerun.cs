namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): running failed checks again (issue 3099).</summary>
internal static partial class Labels
{
    internal static string ReviewRerun(string outcome) => outcome switch
    {
        "rerun" => "The failed checks are running again.",
        "moved" => "The pull request has new commits. No check was run again.",
        _ => "GitHub didn't run any check again. Open the pull request on GitHub to run them.",
    };
}
