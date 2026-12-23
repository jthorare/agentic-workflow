using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Core.Mate;

/// <summary>Names one conversation with the Mate for a client, without the agent's session id. A restart or a cleared session makes another one.</summary>
public static class MateConversation
{
    /// <summary>The name of the conversation an agent session holds.</summary>
    /// <param name="provider">The agent.</param>
    /// <param name="agentSession">The agent's own session id.</param>
    /// <returns>32 hex characters.</returns>
    public static string Of(string provider, string agentSession) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(provider + "/" + agentSession)))[..32];
}
