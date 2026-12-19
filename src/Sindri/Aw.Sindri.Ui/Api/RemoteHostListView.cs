namespace Aw.Sindri.Ui.Api;

/// <summary>'sindri remote list --json': the added hosts and the ssh config aliases not added yet.</summary>
/// <param name="Hosts">The hosts.</param>
/// <param name="Suggestions">The aliases.</param>
internal sealed record RemoteHostListView(IReadOnlyList<RemoteHostView>? Hosts, IReadOnlyList<string>? Suggestions);
