namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>One line of the peek's "How health is worked out" list (issue 3168).</summary>
/// <param name="Text">The rule, as the server words it.</param>
/// <param name="IsMatched">True for the rule that gave the project's health now.</param>
internal sealed record ProjectHealthRuleRow(string Text, bool IsMatched)
{
    /// <summary>The words beside the matched rule, so colour never carries it alone; empty for the others.</summary>
    public string MatchedText => IsMatched ? Labels.ProjectHealthRuleMatched : string.Empty;

    /// <summary>The row's accessible name: the rule, then the mark when it matched.</summary>
    public string SpokenText => IsMatched ? Text + " " + Labels.ProjectHealthRuleMatched : Text;
}
