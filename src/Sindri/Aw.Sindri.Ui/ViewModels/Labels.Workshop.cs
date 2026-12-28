namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the labels of the commands that start a repo's app (issue 7047).</summary>
internal static partial class Labels
{
    private static Dictionary<string, string> WorkshopActions() => new(StringComparer.Ordinal)
    {
        ["ApproveWorkshop"] = "Approve how the app starts",
    };
}
