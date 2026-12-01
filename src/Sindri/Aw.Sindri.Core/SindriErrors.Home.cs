using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-HOME-002: no Home row has that id (home spec §10); answered with HTTP 404.</summary>
    public static readonly ErrorDefinition HomeNotFound = new("SND-HOME-002", ErrorKind.NotFound, "No such Home row.");

    /// <summary>SND-HOME-007: a typed snooze time can't be read (home spec §10); answered with HTTP 400.</summary>
    public static readonly ErrorDefinition HomeSnoozeUnreadable = new("SND-HOME-007", ErrorKind.Invalid, "A typed snooze time can't be read.");

    /// <summary>SND-HOME-008: a snooze time is in the past or more than 365 days away (home spec §5.3, §10); answered with HTTP 400.</summary>
    public static readonly ErrorDefinition HomeSnoozeOutOfRange = new("SND-HOME-008", ErrorKind.Invalid, "A snooze time is in the past or over 365 days away.");

    /// <summary>The Home codes (home spec §10), for <see cref="All"/>.</summary>
    private static ErrorDefinition[] EveryHome() => [HomeNotFound, HomeSnoozeUnreadable, HomeSnoozeOutOfRange];
}
