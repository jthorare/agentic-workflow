namespace Aw.Forge.Infrastructure.World;

/// <summary>Who wrote one reply of the file/fake forge, and when.</summary>
internal sealed class WorldReplyBy
{
    public string Author { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }
}
