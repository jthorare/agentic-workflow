using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.PhonePush;
using Aw.Sindri.Features.RemoteAccess;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// Remote access (boards PR 13): on, off, mint a pair code and revoke a device are desk commands, none of them open to a paired device. Off and revoke are any
/// person's or agent session's; on and a pair code also need this start's token, which a sandboxed session can't read. PairDevice is the device's own one-time exchange on the remote port (an issue: it
/// answers a credential once and appends no event). The reads (status, session, the page) are queries and have no row.
/// </summary>
internal static class RemoteRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        Desk("TurnRemoteOn", typeof(TurnRemoteOnRequest), "/sindri/remote/on", "sindri remote on"),
        Desk("TurnRemoteOff", typeof(TurnRemoteOffRequest), "/sindri/remote/off", "sindri remote off"),
        Desk("MintPairCode", typeof(MintPairCodeRequest), "/sindri/remote/pair-codes", "sindri remote pair"),
        Desk("RevokeDevice", typeof(RevokeDeviceRequest), "/sindri/remote/devices/{id}/revoke", "sindri remote revoke <device>"),
        new(ActionId.From("PairDevice"), typeof(PairDeviceRequest), Variant: null, ActionClass.Issue, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", SindriRoutes.AppPair, ShellRows.Form("sindri remote pair"), "ready"),
        new(ActionId.From("IssueSocketTicket"), typeof(IssueSocketTicketRequest), Variant: null, ActionClass.Issue, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/app/ticket", ShellRows.Form("sindri remote pair"), "ready"),
        Own("SetPushAddress", typeof(SetPushAddressRequest), "PUT"),
        Own("ClearPushAddress", typeof(ClearPushAddressRequest), "DELETE"),
    ];

    // a paired device's own notification address: the service takes no other caller
    private static CommandRow Own(string action, Type type, string method) =>
        new(ActionId.From(action), type, Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            method, "/app/push", ShellRows.Form("sindri remote status"), "ready")
        { OwnerOnly = true };

    private static CommandRow Desk(string action, Type type, string route, string cli) =>
        new(ActionId.From(action), type, Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", route, ShellRows.Form(cli), "ready", SessionOk: false);
}
