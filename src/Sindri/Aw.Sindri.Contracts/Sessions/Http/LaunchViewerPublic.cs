using Aw.Sindri.Contracts.Context.Http;
using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>The public form of <c>LaunchViewer</c>: without the viewer's stderr.</summary>
/// <param name="Kind">The viewer kind.</param>
/// <param name="Label">What a person calls it, or null.</param>
/// <param name="Outcome">What it did.</param>
/// <param name="Code">The error code for a failure, otherwise null.</param>
public sealed record LaunchViewerPublic(string Kind, string? Label, ViewerOutcomeKind Outcome, string? Code)
{
    public string? Reason { get; init; }

    /// <inheritdoc />
    public override string ToString() => "LaunchViewerPublic(hidden)";
}
