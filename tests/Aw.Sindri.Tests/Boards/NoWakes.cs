using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Boards;

/// <summary>An empty queue of messages, for reads of a card.</summary>
internal sealed class NoWakes : ICardWakes
{
    public ValueTask<Result<IReadOnlyList<CardWake>>> Open(BoardCardId card, CancellationToken cancellationToken) => ValueTask.FromResult(Unopenable is { } closed ? closed : Results.Success<IReadOnlyList<CardWake>>(Waiting));

    /// <summary>The card's open messages; none by default.</summary>
    public List<CardWake> Waiting { get; } = [];

    /// <summary>What a read by card fails with, or null.</summary>
    public Error? Unopenable { get; set; }

    /// <summary>What a read by launch fails with, or null for the messages in Waiting that name the launch.</summary>
    public Error? Unreadable { get; init; }

    public ValueTask<Result<IReadOnlyList<CardWake>>> OpenFor(string launch, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Unreadable is { } error ? error : Results.Success<IReadOnlyList<CardWake>>([.. Waiting.Where(w => string.Equals(w.Launch, launch, StringComparison.Ordinal))]));

    /// <summary>The messages kept, in order.</summary>
    public List<NewCardWake> Added { get; } = [];

    public ValueTask<Result<CardWakeAdded>> Add(NewCardWake wake, CancellationToken cancellationToken)
    {
        Added.Add(wake);
        return ValueTask.FromResult(Results.Success(new CardWakeAdded(Of(wake), Known: false)));
    }

    private static CardWake Of(NewCardWake wake) => new(wake.Card, wake.Request, wake.Hash, wake.Payload, CardWakeState.Waiting) { Source = wake.Source, Launch = wake.Launch };

    public ValueTask<Result<CardWake?>> Take(BoardCardId card, bool ownerOnly, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<CardWake?>> Next(BoardCardId card, string request, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<Unit>> Settle(string request, bool proven, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<Unit>> Requeue(string request, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<Unit>> Reword(string request, string payload, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<Unit>> Arrived(string request, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<bool>> Again(string request, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<Unit>> Aim(string request, string launch, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<Unit>> Typing(string request, string launch, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<CardWake>>> TypedSince(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<BoardCardId>>> WaitingCards(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<CardWake>>> Uncertain(CancellationToken cancellationToken) =>
        ValueTask.FromResult(Unopenable is { } closed ? closed : Results.Success<IReadOnlyList<CardWake>>([.. Waiting.Where(static w => w.State == CardWakeState.Uncertain)]));

    public ValueTask<Result<IReadOnlyList<CardWake>>> Unrecorded(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<Unit>> Recorded(string request, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <summary>The lines a read by id answers, ahead of <see cref="Kept"/>.</summary>
    public IList<CardWake> Lines { get; } = [];

    public ValueTask<Result<CardWake?>> Find(string request, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(Lines.FirstOrDefault(l => l.Request == request) ?? Kept ?? (Added.Find(w => string.Equals(w.Request, request, StringComparison.Ordinal)) is { } added ? Of(added) : null)));

    /// <summary>The message a look for one request finds; none by default.</summary>
    public CardWake? Kept { get; set; }

    /// <summary>The requests taken back.</summary>
    public List<string> Cancelled { get; } = [];

    public ValueTask<Result<CardWake>> Cancel(string request, CancellationToken cancellationToken)
    {
        Cancelled.Add(request);
        return ValueTask.FromResult(Results.Success(Kept ?? Waiting.Find(w => string.Equals(w.Request, request, StringComparison.Ordinal))!));
    }

    public ValueTask<Result<CardWake>> Drop(string request, string why, CancellationToken cancellationToken) => Cancel(request, cancellationToken);

    public ValueTask<Result<bool>> Release(BoardCardId card, string request, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<int>> Restarted(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<int>> DeliveredSince(BoardCardId card, string keyPrefix, DateTimeOffset since, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(0));
}
