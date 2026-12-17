using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-RECHECK-001: the read's token is not the key's current generation; nothing was recorded.</summary>
    public static readonly ErrorDefinition RecheckStale = new("SND-RECHECK-001", ErrorKind.Conflict, "The recheck token is not current");

    /// <summary>SND-RECHECK-002: the target moved between the first and last page; nothing was recorded and a fresh read is scheduled.</summary>
    public static readonly ErrorDefinition RecheckTargetMoved = new("SND-RECHECK-002", ErrorKind.Conflict, "The target moved during the read");

    /// <summary>SND-RECHECK-003: the board card is gone, moved to another version or hands-off; nothing was recorded and the key's tokens were invalidated.</summary>
    public static readonly ErrorDefinition RecheckCardChanged = new("SND-RECHECK-003", ErrorKind.Conflict, "The board card changed during the read");

    /// <summary>SND-RECHECK-004: another writer changed the key's slot during the check; nothing was recorded.</summary>
    public static readonly ErrorDefinition RecheckSlotRace = new("SND-RECHECK-004", ErrorKind.Conflict, "The recheck slot changed during the check");

    /// <summary>SND-RECHECK-005: a fenced read was asked for but no recheck gate is registered; nothing was recorded.</summary>
    public static readonly ErrorDefinition RecheckUnavailable = new("SND-RECHECK-005", ErrorKind.Unavailable, "No recheck gate is registered");

    /// <summary>SND-RECHECK-006: a recheck slot file could not be read or written; nothing was recorded.</summary>
    public static readonly ErrorDefinition RecheckSlotUnreadable = new("SND-RECHECK-006", ErrorKind.Unavailable, "The recheck slot could not be read or written");
}
