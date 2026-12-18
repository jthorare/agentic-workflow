namespace Aw.Forge.Core.Pulls;

/// <summary>Why a reading is incomplete. Every kind means "do not decide from this".</summary>
public enum ObservationGapKind
{
    /// <summary>The forge or the network failed (a 5xx, a transport error).</summary>
    Unavailable = 1,

    /// <summary>The forge throttled the reading; <see cref="PullObservation.RetryAfter"/> says when to try again.</summary>
    RateLimited = 2,

    /// <summary>The page limit was reached with pages left.</summary>
    PageLimit = 3,

    /// <summary>A next-page link or cursor repeated one already read.</summary>
    RepeatedCursor = 4,

    /// <summary>A page was not the list it should be.</summary>
    MalformedList = 5,

    /// <summary>A next-page link pointed at another host or scheme; it was not followed.</summary>
    ForeignContinuation = 6,

    /// <summary>A GraphQL answer carried errors, with or without partial data.</summary>
    PartialGraphQl = 7,

    /// <summary>A thread's resolved or outdated flag, or its root comment, was missing.</summary>
    MissingFlag = 8,

    /// <summary>The same id came back twice with different content.</summary>
    ConflictingDuplicate = 9,

    /// <summary>The items read don't match the total the forge reported.</summary>
    CountMismatch = 10,

    /// <summary>The head or the base tip changed while the reading ran.</summary>
    TargetMoved = 11,

    /// <summary>The base branch's required-check policy could not be read.</summary>
    PolicyUnknown = 12,

    /// <summary>A check or review could not be tied to the head commit.</summary>
    HeadProvenanceMissing = 13,

    /// <summary>The adapter can't produce this part of a reading (the file and fake adapters, unless seeded).</summary>
    Unsupported = 14,

    /// <summary>The forge refused a read (a 403 or 404 on a list the reading needs).</summary>
    Refused = 15,
}
