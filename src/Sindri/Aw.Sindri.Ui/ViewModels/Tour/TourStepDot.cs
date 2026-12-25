namespace Aw.Sindri.Ui.ViewModels.Tour;

/// <summary>One step indicator dot in the first-run tour (#6111).</summary>
internal sealed class TourStepDot : ObservableObject
{
    internal TourStepDot(int number, string name)
    {
        Number = number;
        Name = name;
    }

    public int Number { get; }
    public string Name { get; }
    public bool IsCurrent { get; internal set => Set(ref field, value); }
    public bool IsVisited { get; internal set => Set(ref field, value); }
}
