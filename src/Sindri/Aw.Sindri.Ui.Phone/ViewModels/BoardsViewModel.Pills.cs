using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>The pills. A read keeps the ones that stay, so VoiceOver keeps its place and a press in progress counts.</content>
internal sealed partial class BoardsViewModel
{
    private readonly ObservableCollection<PhoneChoice> _boards = [];
    private readonly ObservableCollection<PhoneChoice> _pills = [];

    /// <summary>Gets the boards to pick from, empty with one board.</summary>
    public IReadOnlyList<PhoneChoice> Boards => _boards;

    /// <summary>Gets the columns of the board.</summary>
    public IReadOnlyList<PhoneChoice> Columns { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets the row of pills: the columns, then the left-behind pill when there is one.</summary>
    public IReadOnlyList<PhoneChoice> Pills => _pills;

    private static void Keep(ObservableCollection<PhoneChoice> shown, IReadOnlyList<PhoneChoice> read)
    {
        shown.Follow(read, static p => p.Key);
        foreach (var (kept, now) in shown.Zip(read))
        {
            kept.Take(now);
        }
    }

    private void ShowColumns(IReadOnlyList<PhoneChoice> columns)
    {
        Keep(_pills, LeftBehind is null ? columns : [.. columns, LeftBehind]);
        Columns = [.. _pills.Take(columns.Count)];
        LeftBehind = LeftBehind is null ? null : _pills[^1];
    }
}
