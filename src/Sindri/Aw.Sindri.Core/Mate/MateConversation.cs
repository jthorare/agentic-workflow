using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Core.Mate;

/// <summary>Names one conversation with the Mate for a client, without the agent's session id. A restart, a cleared session and another process make another one.</summary>
public static class MateConversation
{
    /// <summary>The name of the conversation that one process holds.</summary>
    /// <param name="provider">The agent.</param>
    /// <param name="agentSession">The agent's own session id.</param>
    /// <param name="pid">The agent's process id.</param>
    /// <param name="startTicks">The agent's start time.</param>
    /// <returns>32 hex characters.</returns>
    public static string Of(string provider, string agentSession, int pid, long startTicks) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{provider}/{agentSession}/{pid}/{startTicks}"))))[..32];
}
