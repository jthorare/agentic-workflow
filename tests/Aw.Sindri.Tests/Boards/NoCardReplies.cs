using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.TerminalDelivery;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A board nobody has replied on: no stored reply, and no agent terminal to send one to.</summary>
internal sealed class NoCardReplies : ICardReplyStore, ICardReplyTerminal
{
    public ValueTask<Result<SavedCardReply?>> Find(BoardCardId card, BoardReplyId reply, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<SavedCardReply?>(value: null));

    public ValueTask<Result<BoardCardReplyRequested?>> Pending(BoardCardId card, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<BoardCardReplyRequested?>(value: null));

    public Result<ICardReplyAttempt> Open(BoardCardReplyRequested request) => SindriErrors.InvalidInput.With("this board takes no replies");

    public ValueTask<TerminalInput> Input(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(TerminalInput.Missing);

    public ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(false);

    public ValueTask<bool> HasDrawn(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(false);

    public ValueTask<bool> Holds(LaunchId launch, string line, CancellationToken cancellationToken) => ValueTask.FromResult(false);

    public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken) => ValueTask.FromResult(CardReplySend.Refused);
}
