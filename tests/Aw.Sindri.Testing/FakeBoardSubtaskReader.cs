using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Testing;

/// <summary>The in-memory <see cref="IBoardSubtaskReader"/>: a fixed set of sub-issues, matched by key ignoring case.</summary>
public sealed class FakeBoardSubtaskReader : IBoardSubtaskReader
{
    private IReadOnlyList<IssueSubtask> _subtasks = [];
    private Error? _failing;

    /// <summary>Stores <paramref name="subtasks"/>.</summary>
    /// <param name="subtasks">The issues that have a parent.</param>
    /// <returns>The same instance.</returns>
    public FakeBoardSubtaskReader With(params IssueSubtask[] subtasks)
    {
        _subtasks = subtasks;
        return this;
    }

    /// <summary>Fails every read with <paramref name="error"/>.</summary>
    /// <param name="error">The error.</param>
    /// <returns>The same instance.</returns>
    public FakeBoardSubtaskReader Failing(Error error)
    {
        _failing = error;
        return this;
    }

    /// <inheritdoc/>
    public ValueTask<Result<IssueSubtaskRead>> Read(IReadOnlyList<string> keys, CancellationToken cancellationToken)
    {
        if (_failing is { } error)
        {
            return ValueTask.FromResult<Result<IssueSubtaskRead>>(error);
        }

        IssueSubtask[] found = [.. _subtasks.Where(s => keys.Contains(s.Parent, StringComparer.OrdinalIgnoreCase) || keys.Contains(s.IssueKey, StringComparer.OrdinalIgnoreCase))];
        return ValueTask.FromResult<Result<IssueSubtaskRead>>(new IssueSubtaskRead(found, ReadAt: null));
    }
}
