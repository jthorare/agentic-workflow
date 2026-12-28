namespace Aw.Sindri.Core.Mate;

/// <summary>Whether the Mate that was started last has started.</summary>
public interface IMateStartReport
{
    /// <summary>Whether it has started, so that it can be typed to.</summary>
    /// <returns>Whether it has started.</returns>
    public bool Started();
}
