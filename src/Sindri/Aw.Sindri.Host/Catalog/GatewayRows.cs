using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.MintGatewayToken;

namespace Aw.Sindri.Host.Catalog;

/// <summary>The gateway endpoint's write: mint a token. Desk class, and the service takes a person or an agent session (SND-AUTH-002 otherwise, OwnerCaller).</summary>
internal static class GatewayRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("MintGatewayToken"), typeof(MintGatewayTokenRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/gateway/tokens", ShellRows.Form("sindri gateway token [--json] [--no-start]"), "cli-only:agent-harness-token"),
    ];
}
