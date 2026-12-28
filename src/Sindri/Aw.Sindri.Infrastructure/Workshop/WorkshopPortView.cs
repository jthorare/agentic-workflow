namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Who listens on a server's port.</summary>
/// <param name="Own">Whether it is the run, and nobody else: only then does an answer on the port come from the server.</param>
/// <param name="Problem">Why the server can't have the port, as a sentence, or null.</param>
internal sealed record WorkshopPortView(bool Own, string? Problem)
{
    /// <summary>What a failure adds when the port did answer, but not from this step.</summary>
    internal const string NotOwn = " from this step itself: the port belongs to another user's program, such as a container's, so Sindri can't tell that it is the step's own server (fix: start the server without a container)";
}
