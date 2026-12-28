using Aw.Kernel;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.StartSession;

internal sealed class FakeOneOffWorktrees : IOneOffWorktrees
{
    private readonly HashSet<string> _live = new(StringComparer.Ordinal);

    public Error? MakeFails { get; set; }

    public string? Status { get; set; }

    /// <summary>What the refusal of a changed tree says on further lines; empty for none.</summary>
    public string RefusalMore { get; set; } = string.Empty;

    /// <summary>Runs where git would delete the tree, with the token git would run under.</summary>
    public Func<CancellationToken, Task>? BeforeRemove { get; set; }

    /// <summary>Runs where git would make the tree; the make is cancelled when its token is, as git's is.</summary>
    public Action? BeforeMake { get; set; }

    public List<string> Names { get; } = [];

    public List<string> Removed { get; } = [];

    public IReadOnlySet<string> Live => _live;

    public ValueTask<Result<OneOffWorktree>> Make(string repoPath, string name, CancellationToken cancellationToken)
    {
        if (MakeFails is { } failure)
        {
            MakeFails = null;
            return ValueTask.FromResult<Result<OneOffWorktree>>(failure);
        }

        BeforeMake?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        Names.Add(name);
        var path = "/wt/demo/" + name;
        _ = _live.Add(path);
        return ValueTask.FromResult<Result<OneOffWorktree>>(new OneOffWorktree(path, name));
    }

    public async ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken)
    {
        if (Status is not null)
        {
            return Core.SindriErrors.WorktreeDirty.With("uncommitted changes" + RefusalMore);
        }

        if (BeforeRemove is { } before)
        {
            await before(cancellationToken).ConfigureAwait(false);
        }

        Removed.Add(path);
        _ = _live.Remove(path);
        return Unit.Value;
    }

    public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => ValueTask.FromResult(Status ?? string.Empty);
}
