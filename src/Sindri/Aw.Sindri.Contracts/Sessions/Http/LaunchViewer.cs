using Aw.Sindri.Contracts.Context.Http;
using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>The viewer part of 'launch.started' (launcher L-10). <c>Detail</c> is the viewer's redacted stderr and stays out of <c>LaunchViewerPublic</c>.</summary>
/// <param name="Kind">The viewer kind ('warp', 'exec-template', 'print'; for a background launch the configured viewer's kind, which opens on takeover, or 'none' when no viewer could be probed).</param>
/// <param name="Label">What a person calls it, or null.</param>
/// <param name="Outcome">What it did.</param>
/// <param name="Code">The error code for a failure, otherwise null.</param>
/// <param name="Detail">The viewer's redacted stderr for a failure, otherwise null.</param>
public sealed record LaunchViewer(string Kind, string? Label, ViewerOutcomeKind Outcome, string? Code, string? Detail)
{
    public string? Reason { get; init; }

    /// <inheritdoc />
    public override string ToString() => "LaunchViewer(hidden)";
}
