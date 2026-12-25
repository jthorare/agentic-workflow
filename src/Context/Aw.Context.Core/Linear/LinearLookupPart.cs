namespace Aw.Context.Core.Linear;

/// <summary>A part of the filter choices that is read from Linear, and can fail, on its own.</summary>
public enum LinearLookupPart
{
    /// <summary>The teams with their states, cycles, members and labels.</summary>
    Teams = 0,

    /// <summary>The projects with their lead and teams.</summary>
    Projects = 1,

    /// <summary>The initiatives with their owner, parent and projects.</summary>
    Initiatives = 2,
}
