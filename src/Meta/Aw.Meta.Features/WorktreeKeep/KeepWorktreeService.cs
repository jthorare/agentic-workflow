using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Meta.Features.WorktreeKeep;

/// <summary>Keeps one worktree from every sweep until it is released (issue 4604).</summary>
internal sealed class KeepWorktreeService : IService<KeepWorktreeRequest, KeepWorktreeResponse>
{
    public ValueTask<Result<KeepWorktreeResponse>> Handle(KeepWorktreeRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("worktree-keep is not built yet");
}
