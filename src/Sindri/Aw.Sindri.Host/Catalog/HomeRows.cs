using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.MarkHomeRowDone;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// The Home writes on Sindri's own state (home spec §5.4, §8): Done and its Undo. Desk class and the owner's only, so no agent session (SND-AUTH-002); a session may read Home.
/// Snooze and mute join here with their phases.
/// </summary>
internal static class HomeRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        Row("MarkHomeRowDone:done", "done", "sindri home done <id> [--version <n>] [--head-sha <sha>]"),
        Row("MarkHomeRowDone:undo", "undo", "sindri home undo <id> [--version <n>]"),
    ];

    private static CommandRow Row(string action, string variant, string cli) =>
        new(ActionId.From(action), typeof(MarkHomeRowDoneRequest), variant, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/home/rows/{id}/" + variant, ShellRows.Form(cli), "ready", SessionOk: false);
}
