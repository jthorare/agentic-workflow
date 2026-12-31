using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The graph edits (<see cref="GraphEditViewModel"/>, continued): which exit a connection leaves a step by (#5843).</summary>
internal sealed partial class GraphEditViewModel
{
    // why: an edge with no output leaves by 'out', so it is not written
    private const string UsualExit = "out";

    private Func<string?, Task>? _byExit;

    /// <summary>True while the list of exits is open.</summary>
    public bool IsPickingExit => _mode == Mode.Exit;

    /// <summary>The selected node's exits while the list is open; empty otherwise.</summary>
    public IReadOnlyList<ExitChoice> Exits => _mode == Mode.Exit && Selected is { } node
        ? [.. node.Exits.Select(static e => new ExitChoice(e, string.Equals(e, UsualExit, StringComparison.Ordinal) ? Labels.WfEditUsualExit : e))]
        : [];

#pragma warning disable CA1822, MA0041 // fixed words are a property because the view binds them
    /// <summary>The exit list's heading.</summary>
    public string PickExitText => Labels.WfEditPickExit;
#pragma warning restore CA1822, MA0041

    /// <summary>Goes on with the connect or the new step by the exit picked.</summary>
    /// <param name="exit">The exit's name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task PickExit(string exit, CancellationToken cancellationToken)
    {
        if (_mode != Mode.Exit || _byExit is not { } next || !await EnsureLoaded(cancellationToken).ConfigureAwait(true) || !StillSame)
        {
            return;
        }

        SetMode(Mode.None);
        await next(string.Equals(exit, UsualExit, StringComparison.Ordinal) ? null : exit).ConfigureAwait(true);
    }

    // A step with one exit goes on at once; with more, the list is opened and PickExit goes on.
    private Task ByExit(Func<string?, Task> next, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Selected is not { Exits.Count: > 1 })
        {
            return next(null);
        }

        _byExit = next;
        SetMode(Mode.Exit);
        return Task.CompletedTask;
    }

    private Task Open(WorkflowBlock block, string? after, string? exit)
    {
        OpenNewStep?.Invoke(block, FreshId(block.Type), after, exit);
        return Task.CompletedTask;
    }
}
