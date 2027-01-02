using System.Runtime.CompilerServices;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Setup;
using Aw.Sindri.Ui.Api.Setup;

namespace Aw.Sindri.Ui.Api;

/// <summary>The setup read (<see cref="SindriApiClient"/>, continued; setup-once spec §7).</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<SetupView>> Setup(Uri api, CancellationToken cancellationToken) => Get<SetupView>(api, SetupRoutes.Read, cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<JobStarted>> AddRepo(Uri api, AddRepoRequest request, CancellationToken cancellationToken) =>
        Call<JobStarted>(api, HttpMethod.Post, SetupRoutes.Repos, cancellationToken, new CallOptions(Content: Payload.From(request, Json)));

    /// <inheritdoc />
    public Task<Result<JobStarted>> RegisterMcp(Uri api, RegisterMcpRequest request, CancellationToken cancellationToken) =>
        Call<JobStarted>(api, HttpMethod.Post, SetupRoutes.Mcp, cancellationToken, new CallOptions(Content: Payload.From(request, Json)));

    /// <inheritdoc />
    public async IAsyncEnumerable<Result<RepoScanLineView>> ScanRepos(Uri api, string? root, int? depth, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var opened = await Open<RepoScanLineView>(new Uri(api, SetupRoutes.Scan(root, depth)),
            "application/x-ndjson", CallTimeout, cancellationToken).ConfigureAwait(false);
        if (opened.IsError) { yield return opened.Error; yield break; }
        using var response = opened.Value;
        var stream = await Body(response, cancellationToken).ConfigureAwait(false);
        if (stream is null) { yield return Nothing(api); yield break; }
        using var reader = new StreamReader(stream, Encoding.UTF8);
        Result<string?> next;
        while ((next = await NextScanLine(reader, api, cancellationToken).ConfigureAwait(false)) is { IsSuccess: true, Value: { } text })
        {
            var parsed = ParseScanLine(text);
            yield return parsed;
            if (parsed.IsError) { yield break; }
        }

        if (next.IsError) { yield return next.Error; }
    }

    private async Task<Result<string?>> NextScanLine(StreamReader reader, Uri api, CancellationToken cancellationToken)
    {
        try
        {
            while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                if (line.Length > 0) { return line; }
            }

            return (string?)null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            // A read that the caller's own Stop broke is a cancel, not a lost Sindri.
            cancellationToken.ThrowIfCancellationRequested();
            return Nothing(api);
        }
    }

    private static Result<RepoScanLineView> ParseScanLine(string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line);
        return AwJson.Deserialize<RepoScanEndView>(bytes, Json) is { IsSuccess: true, Value.Done: true } end ? new RepoScanLineView(Row: null, End: end.Value)
            : AwJson.Deserialize<RepoScanRowView>(bytes, Json) is { IsSuccess: true } row ? new RepoScanLineView(Row: row.Value, End: null)
            : SindriUiErrors.BadAnswer.With($"{SetupRoutes.Repos} answered with something this build can't read");
    }
}
