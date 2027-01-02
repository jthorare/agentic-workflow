using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One row of the list beside the picked item. It stays the same row, and so the same button, while its item's words change.</summary>
internal sealed class ListRow(string id, PhoneCommand open) : ObservableObject, IListRow
{
    public string Title { get; private set => Set(ref field, value); } = string.Empty;

    public string Summary { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets a third line, or null.</summary>
    public string? Detail { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether its item is the picked one.</summary>
    public bool IsOn { get; private set => Set(ref field, value); }

    /// <summary>Gets the line that says what is wrong with its answer, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    /// <summary>Gets what VoiceOver reads.</summary>
    public string Spoken { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets what picks its item.</summary>
    public PhoneCommand Open { get; } = open;

    /// <summary>Gets which item it stands for.</summary>
    public string Id { get; } = id;

    internal void Show(IListed item, bool isOn)
    {
        (Title, Summary, Detail, IsOn, Problem) = (item.Title, item.Summary, item.Detail, isOn, ProblemOf(item));
        Spoken = string.Join(", ", new[] { Title, Summary, item.DetailSpoken ?? string.Empty, Problem ?? string.Empty, isOn ? "selected" : string.Empty }
            .Where(static t => t.Length > 0));
    }

    private static string? ProblemOf(IListed item) =>
        item.Why?.Text is not null ? PhoneLabels.NotSent : item.IsAnswerOld ? PhoneLabels.CheckAnswer : null;
}
