namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>One tab over an opened concept's list (#3674): All, Code, Features or Records, with the count it holds, then Pages (#4274), which shows the Pages and actions section, then Map (#4830), which draws the concept's cut map.</summary>
/// <param name="Key">all, code, feature, record, pages or map.</param>
/// <param name="Text">The words on the tab: "Code 1980".</param>
/// <param name="IsSelected">True for the tab the list is of, or for Pages while its section shows.</param>
/// <param name="CanChoose">False for a tab that holds nothing: it shows 0 and does not answer a click.</param>
internal sealed record ConceptTabItem(string Key, string Text, bool IsSelected, bool CanChoose);
