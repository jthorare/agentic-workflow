using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The 'boards.babysitter:' block (boards spec PR 6): pins which GitHub logins may trigger automated PR babysitter comment replies.</summary>
/// <param name="AllowedReviewers">GitHub logins whose PR review comments may trigger automated babysitter fixes (case-insensitive); empty or null fails closed.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BoardBabysitterSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? AllowedReviewers = null)
{
    /// <summary>True when <paramref name="login"/> matches an entry in <see cref="AllowedReviewers"/> (case-insensitive, trimmed); false when the allowlist is absent or empty.</summary>
    /// <param name="login">The GitHub commenter or reviewer login.</param>
    /// <returns>True when allowlisted; false otherwise.</returns>
    public bool Allows(string? login)
    {
        if (string.IsNullOrWhiteSpace(login) || AllowedReviewers is not { Count: > 0 })
        {
            return false;
        }

        var trimmed = login.Trim();
        return AllowedReviewers.Any(a => !string.IsNullOrWhiteSpace(a) && string.Equals(a.Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
    }
}
