using Aw.Sindri.Contracts.Ids;
using Aw.Sindri.Contracts.Sessions.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The body of POST /sindri/items/{itemId}/open: '{mode, target?, itemVersion}'; the item comes from the route (UI spec E-1).</summary>
/// <param name="Mode">'open', 'attach' or 'resume' (required: a missing or unknown one is a 400).</param>
/// <param name="Target">The agent the person picked, an agent id (pattern only), or absent for the remembered one.</param>
/// <param name="ItemVersion">The version the human saw (required: a missing one is a 400).</param>
public sealed record OpenItemBody(LaunchMode Mode, long ItemVersion, AgentId? Target = null);
