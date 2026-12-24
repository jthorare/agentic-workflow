namespace Aw.Sindri.Ui.Api.Linear;

/// <summary>200 of POST /sindri/linear/issues/{key}/comments.</summary>
/// <param name="Outcome">"applied".</param>
/// <param name="ClientId">The app's client id, echoed.</param>
/// <param name="Comment">The posted comment.</param>
/// <param name="Slow">True when it landed only on the re-read ("Posted (Linear was slow to answer)").</param>
/// <param name="Warning">"SND-LINEAR-013" when Linear has the comment and Sindri's store missed it (the next sync brings it); any other code is the error of Sindri's own event record, which nothing repairs (#5485).</param>
internal sealed record LinearCommentPosted(string Outcome, string ClientId, LinearComment Comment, bool Slow, string? Warning = null) : LinearWriteOutcome;
