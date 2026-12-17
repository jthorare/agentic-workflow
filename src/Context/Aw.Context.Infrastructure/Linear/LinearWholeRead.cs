using Aw.Context.Core;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Linear;

/// <summary>
/// One read that must be whole: every page of a list and of the lists inside its nodes, or an error. What it returns replaces the stored rows, so a list cut short would read as rows Linear removed.
/// Each call gets the call deadline, and the read as a whole gets <see cref="Calls"/> times that.
/// </summary>
/// <param name="client">The Linear client.</param>
/// <param name="deadline">How long one call gets.</param>
/// <param name="clock">The clock the read is timed by, from when it is made.</param>
internal sealed class LinearWholeRead(LinearClient client, TimeSpan deadline, TimeProvider clock)
{
    private const int Calls = 4;
    private readonly long _started = clock.GetTimestamp();

    /// <summary>Reads every node of a list.</summary>
    /// <param name="list">What to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <typeparam name="TData">The operation's data record.</typeparam>
    /// <typeparam name="TNode">The node record.</typeparam>
    /// <returns>The nodes, or the first error.</returns>
    public ValueTask<Result<List<TNode>>> All<TData, TNode>(LinearList<TData, TNode> list, CancellationToken cancellationToken) => client.Pages(list, Left, cancellationToken);

    /// <summary>Reads the pages of a nested list after the one that came with its node.</summary>
    /// <param name="list">The list and its first page.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <typeparam name="TData">The operation's data record.</typeparam>
    /// <typeparam name="TNode">The node record.</typeparam>
    /// <returns>The nodes of every page as one, or the first error.</returns>
    public async ValueTask<Result<LinearConnection<TNode>>> Rest<TData, TNode>(LinearNestedList<TData, TNode> list, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(list);
        List<TNode> nodes = [.. list.First?.Nodes ?? []];
        var page = list.First?.PageInfo;
        while (page is { HasNextPage: true })
        {
            if (page.EndCursor is not { } cursor)
            {
                return ContextErrors.LinearUnexpectedReply.With($"{list.Operation}: Linear says the list goes on and gives no cursor");
            }

            var variables = LinearFilters.ById(list.Id);
            variables["after"] = cursor;
            var data = await client.Query<TData>(list.Operation, variables, Left(), cancellationToken).ConfigureAwait(false);
            if (data.IsError)
            {
                return data.Error;
            }

            if (list.Pick(data.Value) is not { } next)
            {
                return ContextErrors.LinearUnexpectedReply.With($"{list.Operation}: Linear answered without the list");
            }

            nodes.AddRange(next.Nodes);
            page = next.PageInfo;
        }

        return new LinearConnection<TNode>(nodes);
    }

    private TimeSpan Left()
    {
        var left = (deadline * Calls) - clock.GetElapsedTime(_started);
        return left < deadline ? left : deadline;
    }
}
