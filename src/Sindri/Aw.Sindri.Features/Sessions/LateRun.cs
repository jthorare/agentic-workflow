namespace Aw.Sindri.Features.Sessions;

/// <summary>
/// A source's late passes in a row and when the first of them was counted, at the end of that pass (#4649). Only a pass that reads the source moves the count:
/// one that returns early because the process table itself was late, or never reads this source (no session uses it), leaves the count where it was, since
/// without a read there is no evidence either way (#4735).
/// </summary>
internal sealed record LateRun(int Passes, DateTimeOffset Since);
