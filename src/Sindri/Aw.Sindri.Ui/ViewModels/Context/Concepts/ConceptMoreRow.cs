namespace Aw.Sindri.Ui.ViewModels.Context.Concepts;

/// <summary>The line after the pinned rows that says how many pins the cap left out ("+3 more").</summary>
/// <param name="Text">The words.</param>
internal sealed record ConceptMoreRow(string Text)
{
    /// <summary>The automation id of the line.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string AutomationId => "ConceptPinnedMore";
#pragma warning restore CA1822, MA0041
}
