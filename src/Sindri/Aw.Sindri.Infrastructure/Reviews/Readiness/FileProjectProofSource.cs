using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

/// <summary>
/// Reads the proof entries for one pull request from
/// <c language="text">$AW_SINDRI_HOME/reviews/proofs/&lt;repoId&gt;/&lt;number&gt;.json</c>. A missing, unreadable or invalid file
/// returns <see cref="SindriErrors.ReadyProofUnavailable"/> (SND-READY-002), so readiness holds.
/// </summary>
internal sealed class FileProjectProofSource(ISindriHome home) : IProjectProofSource
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(ReadinessJsonContext.Default);
    private readonly string _root = Path.Combine(home.Path, "reviews", "proofs");

    public async ValueTask<Result<IReadOnlyList<ProofEntry>>> Read(ProjectProofRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var path = Path.Combine(_root, request.RepoId.ToString(CultureInfo.InvariantCulture), request.Number.ToString(CultureInfo.InvariantCulture) + ".json");
        if (!File.Exists(path))
        {
            return SindriErrors.ReadyProofUnavailable.With("no project proof for this pull request");
        }

        try
        {
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            var parsed = AwJson.Deserialize<ProofEntry[]>(bytes, _json);
            if (parsed.IsError)
            {
                return SindriErrors.ReadyProofUnavailable.With(parsed.Error.Message);
            }

            return parsed.Value.Any(static e => e is null || string.IsNullOrWhiteSpace(e.Requirement) || !Enum.IsDefined(e.Origin))
                ? SindriErrors.ReadyProofUnavailable.With("the project proof file contains an invalid entry")
                : Results.Success<IReadOnlyList<ProofEntry>>(parsed.Value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ReadyProofUnavailable.With(e.Message);
        }
    }
}
