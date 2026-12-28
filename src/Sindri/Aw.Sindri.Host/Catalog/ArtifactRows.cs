using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.AttachArtifact;

namespace Aw.Sindri.Host.Catalog;

/// <summary>Attaching visual proofs to a pull request (control plane hardening PR 6): a desk command for a person, an agent session or a workflow; the comment goes out under the owner's forge credential.</summary>
internal static class ArtifactRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("AttachArtifact"), typeof(AttachArtifactRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/artifacts/attach", ShellRows.Form("sindri artifact attach --pr <pr> <file>"), "ready", SessionOk: false),
    ];
}
