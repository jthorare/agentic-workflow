using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>The messages waiting for the agent of a card (issue 6030). Every call is one write transaction.</summary>
public interface ICardWakes
{
    /// <summary>
    /// Keeps a message. The same request id with the same hash, or an event key the card already has, keeps nothing and gives the
    /// first row. Refuses another hash (SND-WAKE-005), an uncertain message of the card (SND-WAKE-008) and a full queue (SND-WAKE-006).
    /// </summary>
    /// <param name="wake">The message.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The row, and whether it was there before.</returns>
    public ValueTask<Result<CardWakeAdded>> Add(NewCardWake wake, CancellationToken cancellationToken);

    /// <summary>Marks the card's oldest waiting message as being sent. Nothing while one is being sent or is uncertain.</summary>
    /// <param name="card">The card.</param>
    /// <param name="ownerOnly">Only a message of the owner or the phone: the agent waits on a question, and nothing else may answer it.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The message to send, or null.</returns>
    public ValueTask<Result<CardWake?>> Take(BoardCardId card, bool ownerOnly, CancellationToken cancellationToken);

    /// <summary>Ends the send of a message: delivered, or uncertain when the arrival is not proven.</summary>
    /// <param name="request">The message's request id.</param>
    /// <param name="proven">Whether the arrival is proven.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Settle(string request, bool proven, CancellationToken cancellationToken);

    /// <summary>Puts a message back to waiting: the host refused it before anything was typed.</summary>
    /// <param name="request">The message's request id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Requeue(string request, CancellationToken cancellationToken);

    /// <summary>Takes that waiting message and marks it as being sent, unless another message of the card is in flight.</summary>
    /// <param name="card">The card.</param>
    /// <param name="request">The message's request id.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The message, or null when it may not go.</returns>
    public ValueTask<Result<CardWake?>> Next(BoardCardId card, string request, CancellationToken cancellationToken);

    /// <summary>Gives a waiting message another text. One that is not waiting keeps its text.</summary>
    /// <param name="request">The message's request id.</param>
    /// <param name="payload">The new text.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Nothing.</returns>
    public ValueTask<Result<Unit>> Reword(string request, string payload, CancellationToken cancellationToken);

    /// <summary>Notes the launch a message that waits or is being sent goes to.</summary>
    /// <param name="request">The message's request id.</param>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Aim(string request, string launch, CancellationToken cancellationToken);

    /// <summary>Notes, right before the first key, the launch a message is typed into and the time. A second try keeps the time of the first.</summary>
    /// <param name="request">The message's request id.</param>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Typing(string request, string launch, CancellationToken cancellationToken);

    /// <summary>The delivered messages of all cards that were typed since a time, in the order they were typed.</summary>
    /// <param name="since">The oldest time that counts.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rows.</returns>
    public ValueTask<Result<IReadOnlyList<CardWake>>> TypedSince(DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>The cards with a waiting message and none being sent or uncertain, the one that waits longest first.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The cards.</returns>
    public ValueTask<Result<IReadOnlyList<BoardCardId>>> WaitingCards(CancellationToken cancellationToken);

    /// <summary>The messages of all cards that may not have arrived, oldest first. A card has one at most.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rows.</returns>
    public ValueTask<Result<IReadOnlyList<CardWake>>> Uncertain(CancellationToken cancellationToken);

    /// <summary>The delivered messages whose history line is not noted as written, oldest first.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rows.</returns>
    public ValueTask<Result<IReadOnlyList<CardWake>>> Unrecorded(CancellationToken cancellationToken);

    /// <summary>Notes that a delivered message has its history line.</summary>
    /// <param name="request">The message's request id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Recorded(string request, CancellationToken cancellationToken);

    /// <summary>The message with this request id, or null.</summary>
    /// <param name="request">The request id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The row.</returns>
    public ValueTask<Result<CardWake?>> Find(string request, CancellationToken cancellationToken);

    /// <summary>The card's messages that are waiting, being sent or uncertain, oldest first.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rows.</returns>
    public ValueTask<Result<IReadOnlyList<CardWake>>> Open(BoardCardId card, CancellationToken cancellationToken);

    /// <summary>The messages on their way to a launch's session, oldest first: the ones that wait for it, and the ones being sent to it or to a session not written down yet.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rows. A waiting message that names no launch is not among them.</returns>
    public ValueTask<Result<IReadOnlyList<CardWake>>> OpenFor(string launch, CancellationToken cancellationToken);

    /// <summary>Takes a waiting message back. A message taken back already answers the same. Else SND-WAKE-013 or SND-WAKE-014.</summary>
    /// <param name="request">The message's request id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The row.</returns>
    public ValueTask<Result<CardWake>> Cancel(string request, CancellationToken cancellationToken);

    /// <summary>Gives a waiting message up, because no waiting can get it in, and keeps why. As <see cref="Cancel"/> for a message that is sent or unknown.</summary>
    /// <param name="request">The message's request id.</param>
    /// <param name="why">Why, as a sentence.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The message.</returns>
    public ValueTask<Result<CardWake>> Drop(string request, string why, CancellationToken cancellationToken);

    /// <summary>A person has looked at an uncertain message: the queue goes on and the message is never sent again.</summary>
    /// <param name="card">The card.</param>
    /// <param name="request">The message's request id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when that message of the card is released; false when the card has no uncertain or released message with that id.</returns>
    public ValueTask<Result<bool>> Release(BoardCardId card, string request, CancellationToken cancellationToken);

    /// <summary>The agent's conversation holds an uncertain message: it is delivered. A message that a person released meanwhile stays released.</summary>
    /// <param name="request">The message's request id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Arrived(string request, CancellationToken cancellationToken);

    /// <summary>Marks an uncertain message as being sent once more. It never waits in between, so a stop leaves it uncertain (issue 7124).</summary>
    /// <param name="request">The message's request id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>False when it is not uncertain any more: a person released it.</returns>
    public ValueTask<Result<bool>> Again(string request, CancellationToken cancellationToken);

    /// <summary>At start: a message that was being sent when the process stopped is uncertain. It is not sent again by itself.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>How many became uncertain.</returns>
    public ValueTask<Result<int>> Restarted(CancellationToken cancellationToken);

    /// <summary>How many of the card's delivered messages of one kind were written since a time.</summary>
    /// <param name="card">The card.</param>
    /// <param name="keyPrefix">How the event keys of the kind begin.</param>
    /// <param name="since">The oldest time that counts.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The count.</returns>
    public ValueTask<Result<int>> DeliveredSince(BoardCardId card, string keyPrefix, DateTimeOffset since, CancellationToken cancellationToken);
}
