namespace Aw.Sindri.Features.ListRemoteHosts;

/// <summary>The hosts, and the ssh config aliases not added yet.</summary>
/// <param name="Hosts">The added hosts, by name.</param>
/// <param name="Suggestions">Aliases of the person's ssh config that are not in <paramref name="Hosts"/>.</param>
public sealed record ListRemoteHostsResponse(IReadOnlyList<RemoteHostView> Hosts, IReadOnlyList<string> Suggestions);
