namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What waits for an answer, and the answers that can be given on the card's page.</content>
internal sealed partial class PhoneBoardCard
{
    private NeedsYouCard? _waits;

    /// <summary>
    /// Gets the card of Needs You that waits for an answer to this one, or null when none can be given here. It is the very card of that tab, so an answer
    /// passes the same owner check and the same look at whether the question still waits, and typed words are in both places.
    /// </summary>
    public NeedsYouCard? Waiting => _waits is { TakesAnswer: true } card ? card : null;

    /// <summary>Gets what its agent waits for an answer to while that can't be answered here, or null.</summary>
    // why: beside the answers stands the question they belong to, and the board may have read another one
    public string? Question => Waiting is null ? Talk?.Question ?? Facts.Question : null;

    /// <summary>Gets a value indicating whether Needs You has its question, and only there something can be done.</summary>
    public bool IsInNeedsYou => Waiting is null && (_waits is not null || Talk?.Question is not null);

    /// <summary>Needs You was read.</summary>
    /// <param name="card">Its card about this one, or null.</param>
    internal void ShowWaiting(NeedsYouCard? card)
    {
        _waits = card;
        Asks();
    }

    private void Asks() => Tell(nameof(Waiting), nameof(Question), nameof(IsInNeedsYou));
}
