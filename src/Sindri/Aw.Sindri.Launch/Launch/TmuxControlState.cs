namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What became of a call: <see cref="NotSent"/> may be made again another way, <see cref="Unknown"/> never, because tmux may have run it.</summary>
internal enum TmuxControlState
{
    Answered,
    NotSent,
    Unknown,
}
