using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Core.Mate;

/// <summary>
/// Names one conversation with the Mate for a client, without the agent's session id. A restart, a cleared session and another process make another name.
/// The first half names the transcript, so a client's old name still tells whether a restarted Mate resumed it (issue 5966).
/// </summary>
public static class MateConversation
{
    private const int Half = 16;

    /// <summary>The name of the conversation that one process holds.</summary>
    /// <param name="provider">The agent.</param>
    /// <param name="agentSession">The agent's own session id.</param>
    /// <param name="pid">The agent's process id.</param>
    /// <param name="startTicks">The agent's start time.</param>
    /// <returns>32 hex characters.</returns>
    public static string Of(string provider, string agentSession, int pid, long startTicks) =>
        Hash($"{provider}/{agentSession}") + Hash(string.Create(CultureInfo.InvariantCulture, $"{provider}/{agentSession}/{pid}/{startTicks}"));

    /// <summary>Whether two names are for one transcript. It says nothing about the process: only equal names are one conversation to type into.</summary>
    /// <param name="asked">A name from a client, or null.</param>
    /// <param name="now">The name of the conversation now.</param>
    /// <returns>True when a place in the one is a place in the other.</returns>
    public static bool SameTranscript(string? asked, string now)
    {
        ArgumentNullException.ThrowIfNull(now);
        return asked?.Length == now.Length && asked.AsSpan(0, Half).SequenceEqual(now.AsSpan(0, Half));
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..Half];
}
