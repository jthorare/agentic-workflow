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
    private readonly Func<WallTarget, ISessionSource> _open = open;
    private WallTarget _target = target;
    private ISessionSource _source = open(target);

    /// <summary>Gets or sets what hears the id the session went on under.</summary>
    internal Action<WallTarget> Followed { get; set; } = static _ => { };

    /// <summary>Gets a value indicating whether the agent's own id is still looked for.</summary>
    internal bool Seeks => _target.Proof is not null;

    /// <inheritdoc />
    public async Task<Result<SessionRead>> Read(long? after, string? conversation, CancellationToken cancellationToken)
    {
        var read = await _source.Read(after, conversation, cancellationToken).ConfigureAwait(true);
        // why: a stand-in id has no chat, so only a read without one asks whether the agent has its own id now
        if (_target.Proof is not { } proof || (!read.IsError && read.Value.Chat.Conversation is not null))
        {
            return read;
        }

        var sessions = await list(cancellationToken).ConfigureAwait(true);
        if (sessions.IsError || sessions.Value.Sessions.Where(r => string.Equals(r.Provider, _target.Provider, StringComparison.Ordinal) && proof.Matches(r)).ToList() is not [var row])
        {
            return read;
        }

        _target = new WallTarget(_target.Provider, row.Id);
        _source = _open(_target);
        Followed(_target);
        return await _source.Read(after, conversation, cancellationToken).ConfigureAwait(true);
    }

    /// <inheritdoc />
    public Task<Result<MateMessagesView>> ReadOlder(long before, string conversation, CancellationToken cancellationToken) =>
        _source.ReadOlder(before, conversation, cancellationToken);

    /// <inheritdoc />
    public Task<Result<MateMessageResult>> Send(MateMessageBody body, CancellationToken cancellationToken) => _source.Send(body, cancellationToken);
}
