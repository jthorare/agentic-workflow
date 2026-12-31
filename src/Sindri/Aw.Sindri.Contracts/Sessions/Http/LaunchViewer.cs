
namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>The viewer part of 'launch.started' (launcher L-10). ‘Detail’ is the viewer's redacted stderr and stays out of ‘LaunchViewerPublic’.</summary>
/// <param name="Kind">The viewer kind ('warp', 'exec-template', 'print'; for a background launch the configured viewer's kind, which opens on takeover, or 'none' when no viewer could be probed).</param>
/// <param name="Label">What a person calls it, or null.</param>
/// <param name="Outcome">What it did.</param>
/// <param name="Code">The error code for a failure, otherwise null.</param>
/// <param name="Detail">The viewer's redacted stderr for a failure, otherwise null.</param>
public sealed record LaunchViewer(string Kind, string? Label, ViewerOutcomeKind Outcome, string? Code, string? Detail)
{
    /// <summary>The reason a viewer was skipped on purpose, otherwise null.</summary>
    public string? Reason { get; init; }

    /// <inheritdoc />
    public override string ToString() => "LaunchViewer(hidden)";
}
