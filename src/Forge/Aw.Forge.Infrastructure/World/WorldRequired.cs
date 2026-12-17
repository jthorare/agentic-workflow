namespace Aw.Forge.Infrastructure.World;

/// <summary>One required check context seeded on a world pull request.</summary>
internal sealed class WorldRequired
{
    public string Context { get; set; } = string.Empty;

    public long? AppId { get; set; }

    public string Source { get; set; } = "protection";
}
