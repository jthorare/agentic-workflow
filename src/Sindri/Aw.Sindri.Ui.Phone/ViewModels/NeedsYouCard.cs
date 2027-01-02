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

    string IListed.Summary => IsPlain && Context is { } context ? context : Line;

    bool IListed.IsAnswerOld => Draft.Changed;

    /// <summary>Gets who asks, for which repo and since when, or null for words that this phone kept.</summary>
    public string? Context { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Line"/> only says which workflow asks, as <see cref="Context"/> does.</summary>
    internal bool IsPlain { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Line"/> shows.</summary>
    public bool ShowsLine => !IsPlain && Line.Length > 0;

    /// <summary>Gets a value indicating whether Sindri says that a yes has a high risk.</summary>
    public bool IsHighRisk { get; init; }

    /// <summary>Gets a value indicating whether an answer can be given from this phone.</summary>
    internal bool TakesAnswer => !IsKept && !OnComputerOnly;

    /// <summary>Gets everything it shows and does, as one text: a read that gives the same leaves the card on the screen alone.</summary>
    internal required string Key { get; init; }

    /// <summary>Gets a value indicating whether it can't be answered here.</summary>
    public bool OnComputerOnly => !IsKept && Choices.Count == 0 && SendReply is null;

    /// <summary>Gets a value indicating whether these are only the words that this phone kept: it can't be answered before Sindri is read again.</summary>
    public bool IsKept { get; init; }

    /// <summary>Gets what sends the typed answer to a workflow's question, or null when this isn't one.</summary>
    public PhoneCommand? SendReply { get; init; }

    /// <summary>Gets a value indicating whether an answer can be typed.</summary>
    public bool TakesReply => SendReply is not null;

    /// <summary>Gets why the last answer to this row didn't count, said on its own card. The cards of one row share it.</summary>
    public TapNote Why { get; init; } = new();

    /// <summary>Gets which question it asks: another one under the same row is another value. Empty for a decision.</summary>
    internal string Asks { get; init; } = string.Empty;

    /// <summary>Gets what is typed for it.</summary>
    public Draft Draft { get; } = new();

    /// <summary>Gets what opens the box under the choices.</summary>
    public PhoneCommand Write => field ??= new PhoneCommand(() => Draft.IsOpen = true);

    /// <summary>Gets what VoiceOver calls the box, so that two open questions are told apart.</summary>
    public string BoxName => $"Your answer to {Title}";

    /// <summary>Gets or sets the typed answer.</summary>
    public string Reply
    {
        get => Draft.Text;
        set => Draft.Text = value;
    }

    /// <summary>Takes over what was typed on the card this row had before.</summary>
    /// <param name="before">That card.</param>
    internal void TakeDraft(NeedsYouCard before) => Draft.Take(before.Draft, string.Equals(Asks, before.Asks, StringComparison.Ordinal));
}
