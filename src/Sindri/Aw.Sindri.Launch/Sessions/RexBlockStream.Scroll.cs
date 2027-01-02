using Aw.Kernel;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>Scrolling an open Rex block (<see cref="RexBlockStream"/>, continued): through the kept rows, or the program's own scrolling on the alternate screen.</summary>
internal sealed partial class RexBlockStream
{
    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Scroll(int back, CancellationToken cancellationToken)
    {
        _view.ScrollTo(back);
        return Shown();
    }

    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> Wheel(int delta, int col, int row, CancellationToken cancellationToken)
    {
        if (delta == 0 || _view.ScrollBy(delta))
        {
            return await Shown().ConfigureAwait(false);
        }

        if (ReadOnly || control is not { Open: true })
        {
            return Unit.Value;
        }

        // the counts of a tmux pane: a notch for each three rows to a program that takes the mouse, else a key for each row
        var (alternate, mouse, above) = _view.Program;
        if (mouse)
        {
            var (column, line) = await Cell(control, col, row > 0 ? above + row : 0, cancellationToken).ConfigureAwait(false);
            await Repeat((Math.Abs(delta) + 2) / 3, () => control.Wheel(delta > 0, column, line, cancellationToken)).ConfigureAwait(false);
        }
        else if (alternate)
        {
            await Repeat(Math.Abs(delta), () => control.Key(delta > 0 ? "Up" : "Down", cancellationToken)).ConfigureAwait(false);
        }

        return Unit.Value;
    }

    // Five at most, like a tmux pane. A turn that Rex did not take is not worth trying again.
    private async Task Repeat(int times, Func<Task<RexReply>> turn)
    {
        for (var i = 0; i < Math.Min(times, 5) && (await turn().ConfigureAwait(false)).Answered; i++)
        {
            Chase();
        }
    }

    // Rex drops a wheel outside the block, and the view can be larger than it.
    private static async Task<(int Column, int Row)> Cell(RexBlockControl control, int col, int row, CancellationToken cancellationToken) =>
        await control.Size(cancellationToken).ConfigureAwait(false) is { } size
            ? (Within(col, size.Columns), Within(row, size.Rows))
            : (0, 0);

    // From a cell counted from 1 (0: the middle) to one counted from 0.
    private static int Within(int cell, int cells) => cell > 0 ? Math.Min(cell, cells) - 1 : cells / 2;
}
