using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

/// <summary>
/// The readiness policy file, <c language="text">$AW_SINDRI_HOME/reviews/readiness-policy.json</c>: a revision of 1 or more, positive bot
/// account ids and clean formats that compile. No file is the unconfigured policy (every decision holds); a bad file is SND-READY-001.
/// </summary>
internal sealed class FileReadinessPolicySource(ISindriHome home) : IReadinessPolicySource
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(ReadinessJsonContext.Default);

    public async ValueTask<Result<ReadinessPolicy>> Read(CancellationToken cancellationToken)
    {
        var path = Path.Combine(home.Path, "reviews", "readiness-policy.json");
        if (!File.Exists(path))
        {
            return ReadinessPolicy.Unconfigured;
        }

        try
        {
            var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            var policy = JsonSerializer.Deserialize(text, _json.GetTypeInfo(typeof(ReadinessPolicy))) as ReadinessPolicy;
            return policy is not null && Problem(policy) is null
                ? policy
                : SindriErrors.ReadyPolicyInvalid.With(policy is null ? "the policy file is empty" : Problem(policy)!);   // why: Problem is non-null on this branch
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return SindriErrors.ReadyPolicyInvalid.With(e.Message);
        }
    }

    private static string? Problem(ReadinessPolicy policy)
    {
        if (policy.Revision < 1 || policy.BotAccountIds is null || policy.CleanFormats is null)
        {
            return "revision must be 1 or more, with botAccountIds and cleanFormats lists";
        }

        if (policy.BotAccountIds.Any(id => id <= 0))
        {
            return "a bot account id must be positive";
        }

        foreach (var format in policy.CleanFormats)
        {
            try
            {
                _ = new Regex(format, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            }
            catch (ArgumentException)
            {
                return "a clean format is not a regular expression: " + format;
            }
        }

        return null;
    }
}
