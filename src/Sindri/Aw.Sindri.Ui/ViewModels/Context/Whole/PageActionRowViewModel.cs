namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>One action under a page: its name, a link to its node, and the rest of the row in words.</summary>
/// <param name="Key">The action's node key.</param>
/// <param name="Name">The action's name.</param>
/// <param name="Detail">
/// The rest of the row: "· on Schedule week · also in Approval workflow · 2 decisions · code: SubmitButton.tsx". A no-break space comes before each dot after the first (#4651),
/// so a wrapped line breaks after a separator and never starts with one.
/// </param>
internal sealed record PageActionRowViewModel(string Key, string Name, string Detail)
{
    /// <summary>What joins two parts of the detail: a no-break space, the dot, a space. A line can break after it, never before the dot.</summary>
    internal const string Separator = "\u00A0· ";

    /// <summary>Gets the row as a screen reader reads it, one tab stop: its name, then the rest, with plain spaces.</summary>
    public string RowName => Name + " " + Detail.Replace('\u00A0', ' ');

    /// <summary>Gets a value indicating whether the name is a link to the node's panel: in a concept's drill it is; over the pages in no concept, where no map is drawn, it is plain text.</summary>
    public bool Opens { get; init; } = true;
}
