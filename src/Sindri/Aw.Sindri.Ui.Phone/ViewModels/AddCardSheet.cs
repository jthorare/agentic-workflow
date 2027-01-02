using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A new card. A title that is only an issue's key or link makes that issue's card.</summary>
internal sealed class AddCardSheet : BoardSheet
{
    private readonly string _board;

    internal AddCardSheet(BoardRowView board, string? column, BoardSheetPorts ports)
        : base("Add card", ports)
    {
        _board = board.Id;
        var columns = board.Columns ?? [];
        Column = new PickOne("Column", columns, column ?? (columns.Count > 0 ? columns[0] : string.Empty));
        Add = new PhoneCommand(() => Busy(Send));
    }

    public string Name
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(CanAdd));
        }
    } = string.Empty;

    public PickOne Column { get; }

    public bool CanAdd => !string.IsNullOrWhiteSpace(Name);

    public PhoneCommand Add { get; }

    internal override bool IsDirty => CanAdd;

    private async Task Send()
    {
        var title = BoardText.Clean(Name).Trim();
        if (title.Length == 0)
        {
            Problem = "Give the card a title.";
            return;
        }

        var body = new AddBoardCardBody(_board, title, Column.Value.Length > 0 ? Column.Value : null, TitleMayNameIssue: true);
        if (await Send(() => Api.AddBoardCard(Address, body, CancellationToken.None)).ConfigureAwait(true) is not null)
        {
            Name = string.Empty;
            Leave();
        }
    }
}
