namespace Aw.Sindri.Ui.ViewModels.NeedsYou;

/// <summary>The Needs you list (<see cref="NeedsYouViewModel"/>, continued): the rows' ages.</summary>
internal sealed partial class NeedsYouViewModel
{
    /// <summary>Raises each row's age again and touches nothing else.</summary>
    internal void Age()
    {
        foreach (var row in Seen.Rows)
        {
            row.Replace(row.Entry);
        }
    }
}
