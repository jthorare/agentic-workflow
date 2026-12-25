namespace Aw.Sindri.Ui.Api.Projects;

/// <summary>How fresh one source of the Projects page is ("synced 14 min ago", "still syncing", "sync failed").</summary>
/// <param name="Source">The source ("linear", "github", "context").</param>
/// <param name="State">"ok", "syncing" or "failing".</param>
/// <param name="Text">Sindri's words for the state (no raw error code).</param>
/// <param name="At">When the source last synced; null when it never did.</param>
/// <param name="Code">The source's failure code for a tooltip; null when not failing.</param>
/// <param name="Reconnect">True when connecting or signing in again fixes the failure.</param>
internal sealed record ProjectFreshnessView(string Source, string State, string Text, DateTimeOffset? At, string? Code = null, bool Reconnect = false);
