namespace Aw.Sindri.Features.Sessions;

/// <summary>A source's late passes in a row and when the first of them began (#4649).</summary>
internal sealed record LateRun(int Passes, DateTimeOffset Since);
