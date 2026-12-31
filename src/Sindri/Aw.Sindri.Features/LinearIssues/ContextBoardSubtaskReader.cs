using Aw.Context.Core.Facade;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>A board's sub-issues over Context: the sub-issues under the current caller's scope, so a session sees only its repo's teams, and the feed's time under the owner's.</summary>
/// <param name="scopes">The caller's and the owner's scopes.</param>
/// <param name="engine">Context's facade.</param>
internal sealed class ContextBoardSubtaskReader(LinearScopes scopes, IContextEngine engine) : IBoardSubtaskReader
{
    public async ValueTask<Result<IssueSubtaskRead>> Read(IReadOnlyList<string> keys, CancellationToken cancellationToken)
    {
        var caller = await scopes.Read(owner: false, cancellationToken).ConfigureAwait(false);
        if (caller.IsError)
        {
            return caller.Error;
        }

        var read = await engine.IssueSubtasks(keys, caller.Value, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        IssueSubtask[] found = [.. read.Value.Select(static s => new IssueSubtask(s.Parent, s.Identifier, s.Title, s.StateType, s.StateRaw))];
        return new IssueSubtaskRead(found, found.Length == 0 ? null : await ReadAt(cancellationToken).ConfigureAwait(false));
    }

    // why: the last tick that did not fail; a failing feed must not make old counts look fresh
    private async ValueTask<DateTimeOffset?> ReadAt(CancellationToken cancellationToken)
    {
        var owner = await scopes.Read(owner: true, cancellationToken).ConfigureAwait(false);
        if (owner.IsError)
        {
            return null;
        }

        var progress = await engine.Progress(owner.Value, cancellationToken).ConfigureAwait(false);
        return progress.IsError ? null : progress.Value.FirstOrDefault(static p => string.Equals(p.Source.Value, "linear", StringComparison.Ordinal))?.LastCommit;
    }
}
