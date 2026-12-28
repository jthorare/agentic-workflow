namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The labels of the wake call and its take back (issue 6030).</summary>
internal static partial class Labels
{
    // why here: Labels.Actions.cs is at its 300 lines, so another area's rows come in through this list, which it already reads
    // why a method: the order of static fields across the parts of a class is not defined
    private static KeyValuePair<string, string>[] WakeActions() => [new("WakeCardAgent", "Wake the agent"), new("CancelCardWake", "Take the message back"), .. ReviewFindingActions()];
}
