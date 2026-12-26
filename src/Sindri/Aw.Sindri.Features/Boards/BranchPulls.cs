#pragma warning disable CS9113, MA0182, IDE0005 // red stub
using Aw.Kernel;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.Boards;

/// <summary>The open pull request of a branch.</summary>
internal sealed class BranchPulls(BoardRepos repos, IForgeRepos forges, IPullRequests pulls)
{
    internal ValueTask<Result<CardPull?>> Of(CardBranch branch, CancellationToken cancellationToken) => throw new NotSupportedException();
}
