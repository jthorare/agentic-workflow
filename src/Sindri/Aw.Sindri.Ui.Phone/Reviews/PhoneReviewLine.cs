using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>One line of a panel: a check, a run, a comment.</summary>
/// <param name="Title">What it is.</param>
/// <param name="Detail">What is known of it, or an empty text.</param>
/// <param name="Chip">How it stands, in words, or null.</param>
internal sealed record PhoneReviewLine(string Title, string Detail, PhoneChip? Chip = null)
{
    public IReadOnlyList<PhoneChip> Chips => Chip is null ? [] : [Chip];

    /// <summary>Gets the web page behind it, or null.</summary>
    public Uri? Address { get; init; }

    public bool HasLink => Address is not null;

    /// <summary>Gets what sends it to an agent, or null for a line that needs no fix.</summary>
    public PhoneCommand? Fix { get; init; }

    public string OpenSpoken => $"Open {Title} on the web";

    public string FixSpoken => $"Send as fix task: {Title}";
}
