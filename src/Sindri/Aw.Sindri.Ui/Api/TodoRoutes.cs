using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Ui.Api;

/// <summary>The paths of the todo calls (todo spec §4.4). The id is escaped as one segment.</summary>
internal static class TodoRoutes
{
    private const string Root = SindriRoutes.TodoRoot;

    internal static string List(string state) => $"{Root}?state={Uri.EscapeDataString(state)}";

    internal static string Add => Root;

    internal static string One(string id) => $"{Root}/{Uri.EscapeDataString(id)}";

    internal static string Change(string id) => One(id) + "/change";

    internal static string Done(string id) => One(id) + "/done";

    internal static string Reopen(string id) => One(id) + "/reopen";

    internal static string Remove(string id) => One(id) + "/remove";

    internal static string Restore(string id) => One(id) + "/restore";

    internal static string Note => Root + "/note";

    internal static string Keep(string id) => One(id) + "/keep";

    internal static string KeepUndo(string id) => Keep(id) + "/undo";

    internal static string HoldApply => Note + "/hold/apply";

    internal static string HoldRestore => Note + "/hold/restore";

    internal static string HoldUndo => Note + "/hold/undo";

    internal static string NoteCheck => Note + "/check";

    internal static string NoteImport => Note + "/import";

    internal static string NoteSet => Note + "/set";

    internal static string NoteStop => Note + "/stop";
}
