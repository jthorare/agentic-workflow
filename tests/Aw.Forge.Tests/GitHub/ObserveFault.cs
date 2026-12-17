namespace Aw.Forge.Tests.GitHub;

/// <summary>A fault one page of an <see cref="ObserveServer"/> list can answer with.</summary>
public enum ObserveFault
{
    /// <summary>A 502 with no body.</summary>
    BadGateway = 1,

    /// <summary>A 200 whose body is not the list.</summary>
    Malformed = 2,

    /// <summary>A next link (or cursor) that repeats the page just read.</summary>
    RepeatLink = 3,

    /// <summary>A next link to another host.</summary>
    ForeignLink = 4,

    /// <summary>A 429 with Retry-After: 42.</summary>
    Throttle = 5,

    /// <summary>A GraphQL answer with errors beside partial data.</summary>
    PartialGraphQl = 6,

    /// <summary>A 403 that is not a rate limit.</summary>
    Forbidden = 7,

    /// <summary>A 404.</summary>
    NotFound = 8,

    /// <summary>A next link on the same host but another repository's path.</summary>
    OtherPath = 9,

    /// <summary>A next link in GitHub's id form, but naming another repository's id.</summary>
    OtherRepoId = 10,
}
