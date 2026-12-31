namespace Aw.Hooks.Core.Model;

/// <summary>Arguments and execution environment for a child process run through <see cref="Ports.IProcessRunner"/>.</summary>
public sealed record ProcessRunRequest
{
    /// <summary>Executable name or absolute path.</summary>
    public required string FileName { get; init; }

    /// <summary>Discrete command-line arguments passed via 'ProcessStartInfo.ArgumentList' (never concatenated).</summary>
    public required IReadOnlyList<string> Arguments { get; init; }

    /// <summary>Optional working directory.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>Optional stdin payload piped to the child process (handles payloads past 128 KiB safely).</summary>
    public string? StdinText { get; init; }

    /// <summary>Optional environment overrides applied to the child process (null value removes the variable).</summary>
    public IReadOnlyDictionary<string, string?>? EnvironmentVariables { get; init; }

    /// <summary>When true, inserts '--' before positional arguments in <see cref="PositionalArguments"/>.</summary>
    public bool InsertEndOfOptions { get; init; }

    /// <summary>Positional arguments appended after '--' when <see cref="InsertEndOfOptions"/> is true.</summary>
    public IReadOnlyList<string> PositionalArguments { get; init; } = [];

    /// <summary>Let a wrapped script run its host signal trap and return its own exit status.</summary>
    public bool ForwardHostSignals { get; init; }

    /// <summary>Optional timeout for the child process.</summary>
    public TimeSpan? Timeout { get; init; }
}
