namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Connections page's Remote hosts section and the Not running card's remote line. Never a served sentence, except a keeper's reason, which the section shows as it comes.</summary>
internal static partial class Labels
{
    /// <summary>The section's title.</summary>
    internal const string RemoteHostsTitle = "Remote hosts";

    /// <summary>The section with no host.</summary>
    internal const string RemoteHostsEmpty = "No hosts yet. Add one to use the Sindri that runs on another computer over ssh.";

    /// <summary>The section when the head has no way to connect.</summary>
    internal const string RemoteHostsUnavailable = "Remote hosts aren't available in this build.";

    /// <summary>The section when the list can't be read.</summary>
    internal const string RemoteHostsUnreadable = "Couldn't read the remote hosts just now.";

    /// <summary>The add box's placeholder.</summary>
    internal const string RemoteHostWatermark = "user@host or a name from your ssh config";

    /// <summary>The add box's accessible name.</summary>
    internal const string RemoteHostAddBoxName = "Host to add";

    /// <summary>The suggestions pick list's accessible name.</summary>
    internal const string RemoteHostSuggestionsName = "Names from your ssh config";

    /// <summary>The Add button.</summary>
    internal const string RemoteHostAdd = "Add";

    /// <summary>The Add button's accessible name.</summary>
    internal const string RemoteHostAddName = "Add host";

    /// <summary>The add box with text that can't name a host.</summary>
    internal const string RemoteHostInvalid = "That can't be an ssh host. Use letters, digits, '.', '_', '@' and '-', or a name from your ssh config.";

    /// <summary>Chip: connected.</summary>
    internal const string RemoteHostConnected = "Connected";

    /// <summary>Chip: first connect under way.</summary>
    internal const string RemoteHostConnecting = "Connecting…";

    /// <summary>Chip: the tunnel dropped and is made again.</summary>
    internal const string RemoteHostReconnecting = "Reconnecting…";

    /// <summary>Chip: the keeper stopped on something only the person can fix.</summary>
    internal const string RemoteHostNeedsYou = "Needs you";

    /// <summary>Chip: no keeper runs.</summary>
    internal const string RemoteHostDisconnected = "Disconnected";

    /// <summary>The Connect action.</summary>
    internal const string RemoteHostConnect = "Connect";

    /// <summary>The Disconnect action.</summary>
    internal const string RemoteHostDisconnect = "Disconnect";

    /// <summary>The action that points the app at the host.</summary>
    internal const string RemoteHostUse = "Use this host";

    /// <summary>The current host's row says this in place of Use this host.</summary>
    internal const string RemoteHostInUse = "In use";

    /// <summary>The Forget action.</summary>
    internal const string RemoteHostForget = "Forget";

    /// <summary>The Forget confirmation's way out.</summary>
    internal const string RemoteHostKeep = "Cancel";

    /// <summary>The action that points the app back at this computer.</summary>
    internal const string RemoteHostUseThisComputer = "Use this computer";

    /// <summary>The Forget question.</summary>
    /// <param name="host">The host.</param>
    /// <returns>The words.</returns>
    internal static string RemoteHostForgetAsk(string host) => $"Forget {host}? This removes its pairing from this computer.";

    /// <summary>The line above the rows while the app shows a remote host.</summary>
    /// <param name="host">The host.</param>
    /// <returns>The words.</returns>
    internal static string RemoteHostShowing(string host) => $"This app is showing {host}.";

    /// <summary>The Not running card's line for a remote host the app can't reach.</summary>
    /// <param name="host">The host.</param>
    /// <returns>The words.</returns>
    internal static string RemoteHostNotConnected(string host) => $"Showing {host} (not connected).";

    /// <summary>A row action's accessible name: the action, then the host.</summary>
    /// <param name="action">The action's label.</param>
    /// <param name="host">The host.</param>
    /// <returns>The name, such as "Disconnect box".</returns>
    internal static string RemoteHostActionName(string action, string host) => $"{action} {host}";

    /// <summary>A row's accessible name: host, target and state.</summary>
    /// <param name="host">The host.</param>
    /// <param name="chip">The state in words.</param>
    /// <returns>The name.</returns>
    internal static string RemoteHostRowName(string host, string chip) => $"{host}, {chip}";

    /// <summary>A refusal or failure on a row: the app's words, then the code.</summary>
    /// <param name="message">What the port said.</param>
    /// <param name="code">The error code.</param>
    /// <returns>The words.</returns>
    internal static string RemoteHostFailed(string message, string code) => $"{message} ({code})";
}
