using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

/// <summary>
/// Reads one pull request's JSON file under <c language="text">&lt;root&gt;/&lt;repoId&gt;/&lt;number&gt;.json</c>,
/// mapping missing, unreadable or malformed files to <see cref="SindriErrors.ReadyProofUnavailable"/> (SND-READY-002).
/// </summary>
internal static class ReadinessJsonFile
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(ReadinessJsonContext.Default);

    internal static async ValueTask<Result<T>> Read<T>(string root, ProjectProofRequest request, string missingMessage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var path = Path.Combine(root, request.RepoId.ToString(CultureInfo.InvariantCulture), request.Number.ToString(CultureInfo.InvariantCulture) + ".json");
        if (!File.Exists(path))
        {
            return SindriErrors.ReadyProofUnavailable.With(missingMessage);
        }

        try
        {
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            var parsed = AwJson.Deserialize<T>(bytes, _json);
            return parsed.IsError ? SindriErrors.ReadyProofUnavailable.With(parsed.Error.Message) : parsed.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ReadyProofUnavailable.With(e.Message);
        }
    }
}
