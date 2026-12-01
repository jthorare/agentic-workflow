using Aw.Kernel;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Core.Connections;

/// <summary>
/// The stored 'slack:messages' connection as Messages reads it (messages spec §5.1): its parsed name, the lookup with SND-MSG-001, the workspace it is fixed to
/// and the SND-MSG-024 check. Here and not in Core.Messages, which stays pure (ARCH-MESSAGES-001: it uses no other Core namespace).
/// </summary>
public static class SlackMessagesConnection
{
    /// <summary>The connection's name, parsed.</summary>
    public static ConnectionName Key { get; } = ConnectionName.Parse(MessagesConnection.Name).Value;

    /// <summary>The connection as Messages reads it: a store lookup with "no such connection" turned into SND-MSG-001, so every Messages caller says the same fix.</summary>
    /// <param name="lookup">The store's answer for <see cref="Key"/>.</param>
    /// <returns>The connection, SND-MSG-001 when there is none, or the store's own error with only its fixed title.</returns>
    public static Result<Connection> Found(Result<Connection> lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        if (lookup.IsSuccess)
        {
            return lookup;
        }

        return lookup.Error.Code == SindriErrors.ConnectionNotFound.Code
            ? SindriErrors.MessagesNotConnected.With("Messages has no Slack connection yet (fix: sindri messages connect)")
            : ConnectionFailures.Safe(lookup.Error);
    }

    /// <summary>The workspace a stored connection belongs to.</summary>
    /// <param name="connection">The stored 'slack:messages' connection.</param>
    /// <returns>Its workspace id, or null when the row has none (made by hand, or by an older build).</returns>
    public static string? Workspace(Connection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return connection.Config.TryGetValue(MessagesConnection.WorkspaceKey, out var workspace) && workspace.Length > 0 ? workspace : null;
    }

    /// <summary>Whether a token auth.test read may replace the stored one (messages spec §5.1, SND-MSG-024): the first connect fixes the workspace.</summary>
    /// <param name="stored">The stored connection, or null on the first connect.</param>
    /// <param name="auth">What auth.test said about the new token.</param>
    /// <returns>Null when it may; SND-MSG-024 naming both workspace ids when the token is for another workspace.</returns>
    public static Error? SameWorkspace(Connection? stored, SlackAuth auth)
    {
        ArgumentNullException.ThrowIfNull(auth);
        return stored is not null && Workspace(stored) is { } fixedTo && !string.Equals(fixedTo, auth.Workspace, StringComparison.Ordinal)
            ? SindriErrors.MessagesWrongWorkspace.With($"This token is for workspace {auth.Workspace}; this connection is for {fixedTo}. Paste a token from {fixedTo}, or sindri connection remove slack:messages first")
            : null;
    }
}
