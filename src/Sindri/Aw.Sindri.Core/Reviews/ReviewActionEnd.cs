namespace Aw.Sindri.Core.Reviews;

/// <summary>How a custom review action's script ended.</summary>
public enum ReviewActionEnd
{
    /// <summary>It exited on its own; the exit code says how.</summary>
    Exited = 1,

    /// <summary>The shell wasn't found.</summary>
    Missing = 2,

    /// <summary>It ran past its timeout and was killed.</summary>
    TimedOut = 3,

    /// <summary>The caller cancelled the run.</summary>
    Cancelled = 4,
}
