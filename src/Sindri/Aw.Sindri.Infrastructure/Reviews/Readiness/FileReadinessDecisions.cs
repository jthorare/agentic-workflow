using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

/// <summary>
/// The private readiness record: one JSON line per decision in <c language="text">$AW_SINDRI_HOME/reviews/readiness/decisions.jsonl</c>,
/// owner-only. A decision whose input digest is already recorded is not appended again; nothing is ever rewritten.
/// </summary>
internal sealed class FileReadinessDecisions(ISindriHome home) : IReadinessDecisions, IDisposable
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(ReadinessJsonContext.Default);
    private readonly SemaphoreSlim _gate = new(1, 1);

    private readonly string _folder = Path.Combine(home.Path, "reviews", "readiness");

    private string RecordPath => Path.Combine(_folder, "decisions.jsonl");

    public void Dispose() => _gate.Dispose();

    public async ValueTask<Result<bool>> Append(ReadinessDecision decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            OwnerOnly.EnsureDirectory(_folder);
            var held = await Lock(cancellationToken).ConfigureAwait(false);
            await using (held.ConfigureAwait(false))
            {
                return await AppendOnce(decision, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ReadyRecordFailed.With(e.Message);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async ValueTask<bool> AppendOnce(ReadinessDecision decision, CancellationToken cancellationToken)
    {
        if (await Recorded(decision.InputDigest, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        // why: AwJson writes one line (not indented); the newline makes it a JSON-lines record
        byte[] line = [.. AwJson.Serialize(decision, _json), (byte)'\n'];
        await OwnerOnly.Append(RecordPath, line, cancellationToken).ConfigureAwait(false);
        return true;
    }

    // why: two CLI processes may decide the same input at once; an exclusive handle on a lock file (flock on Unix) makes the
    // read-then-append one step across processes. Retried every 20 ms until free or cancelled.
    private async ValueTask<FileStream> Lock(CancellationToken cancellationToken)
    {
        var path = Path.Combine(_folder, "decisions.lock");
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (File.Exists(path))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async ValueTask<bool> Recorded(string digest, CancellationToken cancellationToken)
    {
        if (!File.Exists(RecordPath))
        {
            return false;
        }

        var needle = "\"inputDigest\":\"" + digest + "\"";
        foreach (var line in await File.ReadAllLinesAsync(RecordPath, cancellationToken).ConfigureAwait(false))
        {
            if (line.Contains(needle, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
