namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Reads what people paste in the Host field: 'joi@mac.local', 'ssh joi@mac.local -p 2222', 'ssh://joi@mac.local:2222'. Anything else,
/// an ssh option it doesn't know and an address with a password in it included, is null: the field keeps it as typed.
/// </summary>
internal static class HostText
{
    /// <summary>Reads one text.</summary>
    /// <param name="text">What is in the field.</param>
    /// <returns>The parts, or null when it isn't an address with more than a host in it.</returns>
    internal static HostParts? Read(string text) => throw new NotSupportedException();

    /// <summary>Whether a text can be a host: a name or an address, and nothing around it.</summary>
    /// <param name="host">The text.</param>
    /// <returns>True when it can.</returns>
    internal static bool IsHost(string host) => throw new NotSupportedException();

    /// <summary>Reads a port.</summary>
    /// <param name="text">The text.</param>
    /// <returns>1 to 65535, or null.</returns>
    internal static int? Port(string text) => throw new NotSupportedException();
}
