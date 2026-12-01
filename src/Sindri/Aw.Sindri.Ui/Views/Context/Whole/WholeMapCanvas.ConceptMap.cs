namespace Aw.Sindri.Ui.Views.Context.Whole;

/// <summary>The concept Map tab's canvas (<see cref="WholeMapCanvas"/>, continued; #4830).</summary>
internal sealed partial class WholeMapCanvas
{
    /// <summary>Gets or sets a value indicating whether this canvas draws the opened concept's cut map instead of the stage's own answer.</summary>
    internal bool UseConceptMap { get; set; }
}
