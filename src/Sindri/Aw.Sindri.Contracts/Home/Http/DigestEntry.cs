using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>One line of a digest (issue 5255).</summary>
/// <param name="Key">The Home or needs-you row it stands for; for a recovery, what recovered ('service:index-sync', 'workflow:nightly'). Wire field 'id'; named Key per AW1001.</param>
/// <param name="Title">What it says, scrubbed by the source that wrote the row.</param>
/// <param name="Repo">The repo it is about, or null.</param>
/// <param name="Since">When it started to need someone; for a recovery, when it worked again.</param>
/// <param name="Route">The deep link to the place to act on it.</param>
/// <param name="New">True when no earlier digest had it as it stands now.</param>
/// <param name="Failures">How many times it failed in the digest's window; 0, and left out, on a decision and on a failed run that no schedule started.</param>
public sealed record DigestEntry(
    [property: JsonPropertyName("id")] string Key,
    string Title,
    RepoName? Repo,
    DateTimeOffset Since,
    string Route,
    bool New,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Failures = 0)
{
    /// <inheritdoc />
    public override string ToString() => "DigestEntry(hidden)";
}
