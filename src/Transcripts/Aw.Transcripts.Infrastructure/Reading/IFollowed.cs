using Aw.Transcripts.Core.Messages;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>One session's transcript that is still being written.</summary>
internal interface IFollowed
{
    /// <summary>Sees what was added since the last call; call it before a page.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>False when the transcript is gone or can't be read.</returns>
    public ValueTask<bool> Follow(CancellationToken cancellationToken);

    /// <summary>The messages after a position, or the newest ones.</summary>
    /// <param name="after">The position; null gives the newest messages.</param>
    /// <param name="most">The most messages to give.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The messages; null when they can't be read.</returns>
    public ValueTask<SessionMessages?> Page(long? after, int most, CancellationToken cancellationToken);

    /// <summary>The newest messages before a place.</summary>
    /// <param name="before">The place.</param>
    /// <param name="most">The most messages to give.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The messages; null when the place is not one in the transcript or they can't be read.</returns>
    public ValueTask<SessionMessages?> PageBefore(long before, int most, CancellationToken cancellationToken);
}
