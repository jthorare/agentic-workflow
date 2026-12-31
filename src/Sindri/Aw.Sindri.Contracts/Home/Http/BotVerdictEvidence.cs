namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Where a clean bot verdict came from, so a reader can check it.</summary>
/// <param name="ReviewKey">The review's immutable forge id.</param>
/// <param name="Url">Its link, or null.</param>
/// <param name="AccountId">The bot account's immutable id.</param>
/// <param name="Commit">The commit it was submitted on (the head).</param>
/// <param name="SubmittedAt">When, or null.</param>
/// <param name="BodyDigest">sha256 of its body.</param>
/// <param name="ParserRevision">The policy revision whose formats matched it.</param>
public sealed record BotVerdictEvidence(
    long ReviewKey,
    string? Url,
    long AccountId,
    string Commit,
    DateTimeOffset? SubmittedAt,
    string BodyDigest,
    int ParserRevision)
{
    /// <inheritdoc />
    public override string ToString() => "BotVerdictEvidence(hidden)";
}
