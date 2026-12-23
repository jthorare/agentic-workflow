namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One thing that waits. Its texts come from agents and repos, and are shown as plain text.</summary>
/// <param name="Title">What it is about.</param>
/// <param name="Line">Why it waits.</param>
/// <param name="Question">What is asked, or null when it can't be answered from the phone.</param>
/// <param name="Choices">The answers, the ones that change nothing first.</param>
internal sealed record NeedsYouCard(string Title, string Line, string? Question, IReadOnlyList<NeedsYouChoice> Choices)
{
    /// <summary>Gets a value indicating whether it can't be answered here.</summary>
    public bool OnComputerOnly => Choices.Count == 0;
}
