namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One row of the list beside the picked item.</summary>
internal sealed record ListRow(IListed Item, bool IsOn, PhoneCommand Open)
{
    public string Title => Item.Title;

    public string Summary => Item.Summary;
}
