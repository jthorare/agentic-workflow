namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): what a finished run produced (#6549).</summary>
internal static partial class Labels
{
    /// <summary>The link to the pull request a run produced.</summary>
    /// <param name="number">Its number.</param>
    /// <returns>The words.</returns>
    internal static string WfPullRequest(string number) => "Pull request #" + number;
}
