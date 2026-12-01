namespace Aw.Sindri.Ui.ViewModels.Context.Concepts;

/// <summary>A quiet label over a group of concept rows ("Pinned", "Changed lately", "All concepts, by size"); no button, so the arrow keys pass over it.</summary>
/// <param name="Key">The section: pinned, active or all.</param>
/// <param name="Text">The words.</param>
internal sealed record ConceptHeaderRow(string Key, string Text)
{
    /// <summary>The automation id of the label ("ConceptSection.pinned").</summary>
    public string AutomationId => "ConceptSection." + Key;
}

/// <summary>The line after the pinned rows that says how many pins the cap left out ("+3 more").</summary>
/// <param name="Text">The words.</param>
internal sealed record ConceptMoreRow(string Text)
{
    /// <summary>The automation id of the line.</summary>
    public string AutomationId => "ConceptPinnedMore";
}
