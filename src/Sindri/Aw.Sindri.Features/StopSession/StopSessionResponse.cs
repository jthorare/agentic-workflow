namespace Aw.Sindri.Features.StopSession;

/// <summary>What became of the agent. One that did not end is an error that says why.</summary>
/// <param name="Outcome"><see cref="Ended"/> or <see cref="Gone"/>.</param>
internal sealed record StopSessionResponse(string Outcome)
{
    /// <summary>The agent ran and was ended.</summary>
    internal const string Ended = "ended";

    /// <summary>The agent had ended already.</summary>
    internal const string Gone = "gone";
}
