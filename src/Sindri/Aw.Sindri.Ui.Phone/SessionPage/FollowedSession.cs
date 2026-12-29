using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.SessionPage;

/// <summary>The conversation of a session that may still have a stand-in id.</summary>
/// <param name="target">The session as the page was opened.</param>
/// <param name="open">The conversation of one id.</param>
/// <param name="list">Reads the live sessions.</param>
internal sealed class FollowedSession(WallTarget target, Func<WallTarget, ISessionSource> open, Func<CancellationToken, Task<Result<SessionList>>> list) : ISessionSource
{
    private readonly ISessionSource _source = open(target);

    /// <summary>Gets or sets what hears the id the session went on under.</summary>
    internal Action<WallTarget> Followed { get; set; } = static _ => { };

    /// <summary>Gets a value indicating whether the agent's own id is still looked for.</summary>
    internal bool Seeks => list is null;

    /// <inheritdoc />
    public Task<Result<SessionRead>> Read(long? after, string? conversation, CancellationToken cancellationToken) => _source.Read(after, conversation, cancellationToken);

    /// <inheritdoc />
    public Task<Result<MateMessagesView>> ReadOlder(long before, string conversation, CancellationToken cancellationToken) =>
        _source.ReadOlder(before, conversation, cancellationToken);

    /// <inheritdoc />
    public Task<Result<MateMessageResult>> Send(MateMessageBody body, CancellationToken cancellationToken) => _source.Send(body, cancellationToken);
}
