using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-HOME-002: no Home row has that id (home spec §10); answered with HTTP 404.</summary>
    public static readonly ErrorDefinition HomeNotFound = new("SND-HOME-002", ErrorKind.NotFound, "No such Home row.");

    /// <summary>SND-HOME-003: a write names an old row version (home spec §10); the message carries the current one; answered with HTTP 409.</summary>
    public static readonly ErrorDefinition HomeVersionMismatch = new("SND-HOME-003", ErrorKind.Conflict, "This row changed since you read it. Read it again and retry.");

    /// <summary>SND-HOME-009: Undo came after its 5 seconds, or there is nothing to undo (home spec §5.4, §10); answered with HTTP 409.</summary>
    public static readonly ErrorDefinition HomeUndoExpired = new("SND-HOME-009", ErrorKind.Conflict, "Undo is only open for 5 seconds after Done.");

    /// <summary>SND-HOME-011: a write names no row version (home spec §10); answered with HTTP 400.</summary>
    public static readonly ErrorDefinition HomeVersionMissing = new("SND-HOME-011", ErrorKind.Invalid, "A Home write names the row version it read.");

    /// <summary>The Home codes (home spec §10), for <see cref="All"/>.</summary>
    private static ErrorDefinition[] EveryHome() => [HomeNotFound, HomeVersionMismatch, HomeUndoExpired, HomeVersionMissing];
}
