using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-HOME-002: no Home row has that id (home spec §10); answered with HTTP 404.</summary>
    public static readonly ErrorDefinition HomeNotFound = new("SND-HOME-002", ErrorKind.NotFound, "No such Home row.");

    /// <summary>SND-HOME-004: the action does not apply to this row as it is (home spec §10): the row is no decision, nothing is recommended, the option is not offered, or Sindri can't answer its source yet.</summary>
    public static readonly ErrorDefinition HomeActionRefused = new("SND-HOME-004", ErrorKind.Invalid, "That action doesn't apply here.");

    /// <summary>SND-HOME-008: a snooze time in the past or more than 365 days away (home spec §10).</summary>
    public static readonly ErrorDefinition HomeSnoozeTime = new("SND-HOME-008", ErrorKind.Invalid, "That isn't a time to snooze until.");

    /// <summary>SND-HOME-011: an act without the versions the person saw (home spec §10).</summary>
    public static readonly ErrorDefinition HomeVersionMissing = new("SND-HOME-011", ErrorKind.Invalid, "Say which version you saw.");

    /// <summary>SND-HOME-013: a text that is empty or over the cap (home spec §10).</summary>
    public static readonly ErrorDefinition HomeTextLength = new("SND-HOME-013", ErrorKind.Invalid, "The text is empty or too long.");

    /// <summary>SND-HOME-016: the evidence or the head commit behind a decision moved since the person read it (home spec §10, issue 5251).</summary>
    public static readonly ErrorDefinition HomeEvidenceMoved = new("SND-HOME-016", ErrorKind.Conflict, "The evidence changed since you read it.");

    /// <summary>SND-HOME-017: the decision is already answered, or its question stopped waiting (issue 5251).</summary>
    public static readonly ErrorDefinition HomeDecisionClosed = new("SND-HOME-017", ErrorKind.Conflict, "That decision is already closed.");

    /// <summary>SND-HOME-018: a newer question took the place of the one the person saw (issue 5251).</summary>
    public static readonly ErrorDefinition HomeAskSuperseded = new("SND-HOME-018", ErrorKind.Conflict, "A newer question took this one's place.");

    /// <summary>SND-HOME-019: the board card the decision belongs to moved since the person read it (issue 5251).</summary>
    public static readonly ErrorDefinition HomeCardMoved = new("SND-HOME-019", ErrorKind.Conflict, "The card changed since you read it.");

    /// <summary>The Home codes (home spec §10), for <see cref="All"/>.</summary>
    private static ErrorDefinition[] EveryHome() =>
        [HomeNotFound, HomeActionRefused, HomeSnoozeTime, HomeVersionMissing, HomeTextLength, HomeEvidenceMoved, HomeDecisionClosed, HomeAskSuperseded, HomeCardMoved];
}
