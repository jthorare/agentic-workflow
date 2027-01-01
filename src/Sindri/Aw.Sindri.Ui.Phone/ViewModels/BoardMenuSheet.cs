namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a person does less often with a board.</summary>
internal sealed class BoardMenuSheet(IReadOnlyList<PhoneChoice> rows, BoardSheetPorts ports) : BoardSheet("Board", ports)
{
    public IReadOnlyList<PhoneChoice> Rows { get; } = rows;
}
