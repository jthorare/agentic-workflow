namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>An item of a tab with a list: what picks it, and the two lines of its row.</summary>
internal interface IListed
{
    /// <summary>Gets what stays the same while the item changes.</summary>
    public string Id { get; }

    public string Title { get; }

    public string Summary { get; }

    /// <summary>Gets the parts of <see cref="Summary"/> with their colours; empty for an item whose summary is a sentence.</summary>
    public IReadOnlyList<PhoneChip> Chips => [];

    /// <summary>Gets what the button beside the row does, or null for a row without one.</summary>
    public PhoneCommand? Act => null;

    /// <summary>Gets what VoiceOver calls that button.</summary>
    public string ActName => string.Empty;

    /// <summary>Gets a third line, or null.</summary>
    public string? Detail => null;

    /// <summary>Gets what VoiceOver reads for the third line, or null.</summary>
    public string? DetailSpoken => Detail;

    /// <summary>Gets why the last answer to it didn't count, or null for an item that takes no answer.</summary>
    public TapNote? Why => null;

    /// <summary>Gets a value indicating whether what is typed for it was typed for an older question.</summary>
    public bool IsAnswerOld => false;
}
