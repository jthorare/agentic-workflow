namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// Writes a proposal answer with the model's text inside the untrusted fence (#4219): for a session caller, and for any caller that sends fence=1. A port because the
/// fence lives in the MCP namespace, which already depends on this one (ARCH-CYCLE-001).
/// </summary>
internal interface IProposalFencing
{
    /// <summary>The answer as a fenced caller reads it.</summary>
    /// <typeparam name="T">A proposal response: the list, one proposal, or the proposal a reject or release answers with.</typeparam>
    /// <param name="answer">The answer.</param>
    /// <returns>The JSON answer with the text fenced.</returns>
    public IResult Fenced<T>(T answer);
}
