using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Launch;

/// <summary>
/// The tier floor a brief's risk sets (#5511 PR 5, #4920 PR 10): work on Terraform, a production teardown or authentication and secrets runs on a strong model, whatever the profile's pick says.
/// The tags read from the brief's own words, with word boundaries so 'author' is not 'auth'. Pure.
/// </summary>
public static partial class RiskFloors
{
    /// <summary>The tag for Terraform and other infrastructure-as-code work.</summary>
    public const string IacTerraform = "iac:terraform";

    /// <summary>The tag for tearing down production or dropping data.</summary>
    public const string ProdDestroy = "prod:destroy";

    /// <summary>The tag for authentication, authorization and secrets.</summary>
    public const string SecurityAuth = "security:auth";

    /// <summary>The risk tags the <paramref name="brief"/> names.</summary>
    /// <param name="brief">The step's brief; null or empty has none.</param>
    /// <returns>The tags, in a fixed order.</returns>
    public static IReadOnlyList<string> TagsOf(string? brief)
    {
        if (string.IsNullOrWhiteSpace(brief))
        {
            return [];
        }

        List<string> tags = [];
        if (Terraform.IsMatch(brief))
        {
            tags.Add(IacTerraform);
        }

        if (Destroy.IsMatch(brief))
        {
            tags.Add(ProdDestroy);
        }

        if (Auth.IsMatch(brief))
        {
            tags.Add(SecurityAuth);
        }

        return tags;
    }

    /// <summary>The floor the <paramref name="brief"/> sets: strong when it names any risk tag, none otherwise.</summary>
    /// <param name="brief">The step's brief.</param>
    /// <returns><see cref="ModelTier.Strong"/> or <see cref="ModelTier.None"/>.</returns>
    public static ModelTier FloorOf(string? brief) => TagsOf(brief).Count > 0 ? ModelTier.Strong : ModelTier.None;

    [GeneratedRegex(@"\b(terraform|tofu|terragrunt|tfstate|tfvars)\b|\.tf\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Terraform { get; }

    [GeneratedRegex(@"\b(drop\s+(the\s+)?(\w+\s+)?(database|table|schema)|rm\s+-rf\s+(/\s*($|\s|\*)|/\*|~|\S*prod)|destroy(ing)?\s+(the\s+)?(prod|production)\b|destroy(ing)?\s+the\s+(\w+\s+)?(database|cluster|stack)|tear\s*(ing)?\s*down\s+(the\s+)?(prod|production)\b|terraform\s+destroy|delete\s+(the\s+)?(prod|production)\b|kubectl\s+delete\s+(namespace|ns)\b|truncate\s+table)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Destroy { get; }

    [GeneratedRegex(@"\b(oauth2?|authn|authz|authentication|authorization|iam|rbac|jwt|sso|saml|secrets?\s+(key|manager|rotation|store)|rotat\w*\s+(the\s+)?(secrets?|tokens?|keys?|credentials?)|credential\s+(rotation|store)|api[ _-]?keys?|password\s+(hash\w*|reset|policy|storage|rotation|manager)|(hash\w*|stor\w*)\s+(the\s+)?passwords?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Auth { get; }
}
