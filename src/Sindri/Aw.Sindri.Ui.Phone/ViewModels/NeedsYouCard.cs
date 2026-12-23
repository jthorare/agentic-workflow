namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One thing that waits. Its texts come from agents and repos, and are shown as plain text.</summary>
/// <param name="Title">What it is about.</param>
/// <param name="Line">Why it waits.</param>
/// <param name="Question">What is asked, or null when it can't be answered from the phone.</param>
/// <param name="Choices">The answers, the ones that change nothing first.</param>
internal sealed record NeedsYouCard(string Title, string Line, string? Question, IReadOnlyList<NeedsYouChoice> Choices) : IListed
{
    /// <summary>Gets which row of Sindri's it is. It stays the same when the card's words change.</summary>
    public required string Id { get; init; }

    string IListed.Summary => Line;

    /// <summary>Gets everything it shows and does, as one text: a read that gives the same leaves the card on the screen alone.</summary>
    internal required string Key { get; init; }

    /// <summary>Gets a value indicating whether it can't be answered here.</summary>
    public bool OnComputerOnly => Choices.Count == 0 && SendReply is null;

    /// <summary>Gets what sends the typed answer to a workflow's question, or null when this isn't one.</summary>
    public PhoneCommand? SendReply { get; init; }

    /// <summary>Gets a value indicating whether an answer can be typed.</summary>
    public bool TakesReply => SendReply is not null;

    /// <summary>Gets or sets the typed answer.</summary>
    public string Reply { get; set; } = string.Empty;
}
