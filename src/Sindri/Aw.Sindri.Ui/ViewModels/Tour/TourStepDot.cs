namespace Aw.Sindri.Ui.ViewModels.Tour;

/// <summary>One step indicator dot in the first-run tour (#6111).</summary>
internal sealed class TourStepDot : ObservableObject
{
    /// <summary>A dot for one step of the tour.</summary>
    /// <param name="number">The 1-based step number.</param>
    /// <param name="name">The accessible name ("Step 1: Welcome to Sindri").</param>
    internal TourStepDot(int number, string name)
    {
        Number = number;
        Name = name;
    }

    /// <summary>The 1-based step number.</summary>
    public int Number { get; }

    /// <summary>The accessible name for the step button.</summary>
    public string Name { get; }

    /// <summary>True while this step is shown.</summary>
    public bool IsCurrent { get; internal set => Set(ref field, value); }

    /// <summary>True once the viewer has moved past this step.</summary>
    public bool IsVisited { get; internal set => Set(ref field, value); }
}
