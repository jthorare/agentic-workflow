using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.MarkHomeRowDone;
using Aw.Sindri.Features.SnoozeHomeRow;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// The Home writes on Sindri's own state (home spec §5.4, §8): Done and its Undo, and Snooze. Desk class and the owner's only, so no agent session (SND-AUTH-002); a session may read Home.
/// Mute joins here with its phase.
/// </summary>
internal static class HomeRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        Row("MarkHomeRowDone:done", "done", "sindri home done <id> [--version <n>] [--head-sha <sha>]"),
        Row("MarkHomeRowDone:undo", "undo", "sindri home undo <id> [--version <n>]"),
        Row("SnoozeHomeRow:snooze", "snooze", "sindri home snooze <id> <when> [--version <n>] [--unless-replied]", typeof(SnoozeHomeRowRequest)),
    ];

    private static CommandRow Row(string action, string variant, string cli, Type? commandType = null) =>
        new(ActionId.From(action), commandType ?? typeof(MarkHomeRowDoneRequest), variant, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/home/rows/{id}/" + variant, ShellRows.Form(cli), "ready", SessionOk: false);
}
