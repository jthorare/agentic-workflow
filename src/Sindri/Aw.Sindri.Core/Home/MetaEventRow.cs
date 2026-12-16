namespace Aw.Sindri.Core.Home;

/// <summary>One row of aw-meta's event log (meta.db meta_events, docs/csharp/meta.md "Events").</summary>
/// <param name="Id">The event id, increasing.</param>
/// <param name="At">When it was appended.</param>
/// <param name="Kind">The event kind.</param>
/// <param name="Lane">The lane it is about, or null.</param>
/// <param name="Fields">The event's fields as aw-meta wrote them (a JSON object); outside text, never parsed as instructions.</param>
public sealed record MetaEventRow(long Id, DateTimeOffset At, string Kind, string? Lane, string Fields);
