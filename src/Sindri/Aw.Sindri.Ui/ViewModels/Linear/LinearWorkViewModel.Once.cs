namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>Each issue once (<see cref="LinearWorkViewModel"/>, continued; #3094): what the open since-you-looked card shows is the top of the list, so the groups below leave it out.</summary>
internal sealed partial class LinearWorkViewModel
{
    // The issues the card draws right now, in its order: none while it is folded or replaced by Connect Linear.
    private IEnumerable<string> CardKeys() =>
        ShowsConnect || IsStripCollapsed ? [] : StripGroups.SelectMany(static g => g.ShownRows).Select(static r => r.Key);

    private void ListEachOnce()
    {
        List<string> above = [.. CardKeys()];
        Mine.Hide(above);
        Teams.Hide(above);
    }

    // The card changed. A selected issue that neither the card nor the list draws now is selected no more; before the list's first answer nothing is known about it.
    private void DrawAnew()
    {
        ListEachOnce();
        if (_list is not null)
        {
            KeepSelection();
        }
    }

    private LinearSinceGroupViewModel NewStripGroup(string heading)
    {
        var group = new LinearSinceGroupViewModel(heading);
        group.ShownRows.CollectionChanged += (_, _) => ListEachOnce();   // Show all takes more issues into the card
        group.Toggled += (_, _) => DrawAnew();   // Show fewer can take the selected one off the page; asked once the rows are patched
        return group;
    }
}
