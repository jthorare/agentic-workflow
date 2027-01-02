using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A new board.</summary>
internal sealed class NewBoardSheet : BoardSheet
{
    private readonly Func<string, Task> _show;

    internal NewBoardSheet(Func<string, Task> show, BoardSheetPorts ports)
        : base("New board", ports)
    {
        _show = show;
        Create = new PhoneCommand(() => Busy(Send));
    }

    public string Name
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(CanCreate));
        }
    } = string.Empty;

    public string Repo { get; set => Set(ref field, value ?? string.Empty); } = string.Empty;

    public string Columns { get; set => Set(ref field, value ?? string.Empty); } = string.Empty;

    public bool CanCreate => !string.IsNullOrWhiteSpace(Name);

    public PhoneCommand Create { get; }

    internal override bool IsDirty => (Name + Repo + Columns).Trim().Length > 0;

    private async Task Send()
    {
        var (name, repo) = (BoardText.Clean(Name).Trim(), BoardText.Clean(Repo).Trim());
        var columns = BoardText.Clean(Columns).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (name.Length == 0)
        {
            Problem = "Give the board a name.";
            return;
        }

        var body = new CreateBoardBody(name, repo.Length > 0 ? repo : null, Columns: columns.Length > 0 ? columns : null);
        if (await Send(() => Api.CreateBoard(Address, body, CancellationToken.None)).ConfigureAwait(true) is not { } made)
        {
            return;
        }

        (Name, Repo, Columns) = (string.Empty, string.Empty, string.Empty);
        Leave();
        if (made.Board is { } board)
        {
            await _show(board.Id).ConfigureAwait(true);
        }
    }
}
