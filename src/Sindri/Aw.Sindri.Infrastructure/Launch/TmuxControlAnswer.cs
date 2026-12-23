namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The answers to the lines of one call, in order, when <paramref name="State"/> is answered.</summary>
internal sealed record TmuxControlAnswer(TmuxControlState State, IReadOnlyList<TmuxControlEvent.Reply> Replies)
{
    public bool Ok => State == TmuxControlState.Answered && Replies.All(static r => r.Ok);
}
