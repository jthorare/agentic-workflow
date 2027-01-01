namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A row that stands for an item of a <see cref="ListDetail"/>, so that a fold of the phone finds the row it goes to.</summary>
internal interface IListRow
{
    /// <summary>Gets which item it stands for.</summary>
    public string Id { get; }

    /// <summary>Gets a value indicating whether its item is the picked one.</summary>
    public bool IsOn { get; }
}
