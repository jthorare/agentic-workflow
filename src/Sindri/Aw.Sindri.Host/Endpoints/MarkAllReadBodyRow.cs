namespace Aw.Sindri.Host.Endpoints;

/// <summary>One pointer of a Mark all read body: '{id, ts}'.</summary>
/// <param name="Id">The conversation.</param>
/// <param name="Ts">The Slack ts the pointer moves to.</param>
internal sealed record MarkAllReadBodyRow(string? Id = null, string? Ts = null);
