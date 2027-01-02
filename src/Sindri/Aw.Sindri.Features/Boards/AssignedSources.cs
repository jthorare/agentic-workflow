using Aw.Context.Core.Linear;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>What only an assigned-to-me sync reads and writes; a part that isn't wired leaves project boards working.</summary>
/// <param name="Assignments">The connected user's open issues.</param>
/// <param name="Writer">Records which cards are on the board.</param>
/// <param name="Progress">How fresh the views are.</param>
/// <param name="Ledger">The ledger the views follow.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed record AssignedSources(ILinearAssignments? Assignments = null,
    BoardWriter? Writer = null, IProjectorStatus? Progress = null, IBoardLedger? Ledger = null);
