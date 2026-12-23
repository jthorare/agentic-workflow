using Aw.RemoteLink.Core;

namespace Aw.Sindri.Host.RemoteLink;

/// <summary>One thing the link told, in the order it happened: a new state, or who answered behind the port.</summary>
/// <param name="State">The new state, or null.</param>
/// <param name="Port">The local port that answered, when <paramref name="Who"/> is set.</param>
/// <param name="Who">The host's Sindri, or null.</param>
internal sealed record HostNews(LinkState? State, int Port = 0, CheckAnswer? Who = null);
