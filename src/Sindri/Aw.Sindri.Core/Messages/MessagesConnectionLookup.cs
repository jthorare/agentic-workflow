using Aw.Kernel;
using Aw.Sindri.Core.Connections;

namespace Aw.Sindri.Core.Messages;

/// <summary>Finds the slack:messages connection (messages spec §5.1) for the status route and the doctor rows: a missing one reads as null, not an error.</summary>
public static class MessagesConnectionLookup
{
    /// <summary>The connection, or null when Messages is not connected.</summary>
    /// <param name="connections">The connection store.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The connection or null, or the store's error.</returns>
    public static async ValueTask<Result<Connection?>> Find(IConnectionStore connections, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connections);
        var name = ConnectionName.Parse(MessagesConnection.Name);
        if (name.IsError)
        {
            return name.Error;
        }

        var found = await connections.Get(name.Value, cancellationToken).ConfigureAwait(false);
        if (found.IsSuccess)
        {
            return found.Value;
        }

        return found.Error.Kind == ErrorKind.NotFound ? Results.Success<Connection?>(value: null) : found.Error;
    }
}
