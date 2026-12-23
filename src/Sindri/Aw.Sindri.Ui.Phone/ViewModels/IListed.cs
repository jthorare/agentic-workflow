namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>An item of a tab with a list: what picks it, and the two lines of its row.</summary>
internal interface IListed
{
    /// <summary>Gets what stays the same while the item changes.</summary>
    public string Id { get; }

    public string Title { get; }

    public string Summary { get; }
}
