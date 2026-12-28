using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Events;

/// <summary>What the event stream and ledger reads show of 'item.open-requested': never what the new session is told, which holds card text and the owner's instructions.</summary>
/// <param name="Launch">The request's launch id.</param>
/// <param name="Item">The item.</param>
/// <param name="Mode">Open, attach or resume.</param>
/// <param name="Target">The agent to run.</param>
/// <param name="ChosenBy">How the agent was chosen.</param>
public sealed record ItemOpenRequestedPublic([property: JsonPropertyName("launchId")] LaunchId Launch, ItemId Item, LaunchMode Mode, AgentId Target, string ChosenBy)
{
    /// <summary>The ended launch this one continues, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LaunchId? Resumes { get; init; }
}
