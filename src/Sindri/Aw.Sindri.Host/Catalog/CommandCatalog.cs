using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// The command catalog (API spec §3.3): the shipped rows and the rows still pending their phase (G7), and the challenge and Step completion rows. Routes and CLI
/// forms are Host facts, so the rows live here; each source is a static class beside it.
/// </summary>
internal sealed class CommandCatalog : ICommandCatalog
{
    public IReadOnlyList<CommandRow> Rows { get; } = [.. ShellRows.All, .. ItemRows.All, .. ProjectRows.All, .. TodoRows.All, .. LinearRows.All,
        .. RequestRows.All, .. ServiceRows.All, .. PendingRows.All, .. MessagesRows.All, .. SessionRows.All, .. GatewayRows.All, .. ContextRows.All,
            .. SetupRows.All, .. SandboxRows.All, .. ReviewRows.All, .. ArtifactRows.All, .. AttachmentRows.All, .. LinearCommentCreateRows.All,
                .. LinearProjectRows.All, .. LinearConnectionRows.All, .. ConnectionRows.All, .. ChallengeRows.All, .. CompleteStepRows.All, .. MemoryRows.All,
                    .. WorkflowRunRows.All, .. WorkflowRows.All, .. ResourceRows.All, .. WorktreeRows.All, .. ToolkitRows.All, .. WorkshopRows.All,
                        .. ProposalRows.All, .. BoardRows.All, .. WakeRows.All, .. HomeRows.All, .. RemoteRows.All];

    public IReadOnlyList<CommandRow> For(Type commandType) => [.. Rows.Where(row => row.CommandType == commandType)];
}
