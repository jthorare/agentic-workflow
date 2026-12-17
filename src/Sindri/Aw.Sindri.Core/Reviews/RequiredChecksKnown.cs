namespace Aw.Sindri.Core.Reviews;

/// <summary>What a writer of a head's <see cref="ReviewSummary"/> knows about the PR's required checks (#5066); <see cref="ReviewSummary.RequiredOpenFor"/> turns it into <see cref="ReviewSummary.RequiredOpen"/>.</summary>
public enum RequiredChecksKnown
{
    /// <summary>The project's settings name no check that applies: the row says "No required checks".</summary>
    NoneNamed,

    /// <summary>The checks were decided on the head, with an open count.</summary>
    Decided,

    /// <summary>The checks couldn't be decided (a forge read failed): the stored count stays.</summary>
    Undecided,
}
