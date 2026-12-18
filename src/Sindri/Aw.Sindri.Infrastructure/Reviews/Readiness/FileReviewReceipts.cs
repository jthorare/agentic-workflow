using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

/// <summary>
/// The receipt store (issue 5222, position 03): one JSON line per receipt in
/// <c language="text">$AW_SINDRI_HOME/reviews/receipts/&lt;repoId&gt;/&lt;number&gt;.jsonl</c>, owner-only. A receipt whose digest is already there
/// is not appended again; nothing is rewritten. The last line is the newest receipt. An exclusive lock file per pull request makes
/// read-then-append one step across processes.
/// </summary>
internal sealed class FileReviewReceipts(ISindriHome home) : IReviewReceipts, IDisposable
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(ReadinessJsonContext.Default);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _root = Path.Combine(home.Path, "reviews", "receipts");

    public void Dispose() => _gate.Dispose();

    public async ValueTask<Result<ReviewReceipt?>> Newest(long repoId, int number, CancellationToken cancellationToken)
    {
        var path = FileOf(repoId, number);
        try
        {
            if (!File.Exists(path))
            {
                return Results.Success<ReviewReceipt?>(value: null);
            }

            var lines = await File.ReadAllLinesAsync(path, cancellationToken).ConfigureAwait(false);
            if (lines.LastOrDefault(l => l.Length > 0) is not { } last)
            {
                return Results.Success<ReviewReceipt?>(value: null);
            }

            var parsed = AwJson.Deserialize<ReviewReceipt>(System.Text.Encoding.UTF8.GetBytes(last), _json);
            return parsed.IsError ? SindriErrors.ReadyReceiptsUnavailable.With(parsed.Error.Message) : Results.Success<ReviewReceipt?>(parsed.Value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ReadyReceiptsUnavailable.With(e.Message);
        }
    }

    public async ValueTask<Result<bool>> Append(ReviewReceipt receipt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var folder = Path.Combine(_root, receipt.RepoId.ToString(CultureInfo.InvariantCulture));
            var path = FileOf(receipt.RepoId, receipt.Number);
            OwnerOnly.EnsureDirectory(folder);
            var held = await Lock(path + ".lock", cancellationToken).ConfigureAwait(false);
            await using (held.ConfigureAwait(false))
            {
                return await AppendOnce(path, receipt, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.ReadyReceiptsUnavailable.With(e.Message);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private static async ValueTask<bool> AppendOnce(string path, ReviewReceipt receipt, CancellationToken cancellationToken)
    {
        var needle = "\"digest\":\"" + receipt.Digest + "\"";
        if (File.Exists(path) && (await File.ReadAllLinesAsync(path, cancellationToken).ConfigureAwait(false)).Any(l => l.Contains(needle, StringComparison.Ordinal)))
        {
            return false;
        }

        // why: AwJson writes one line (not indented); the newline makes it a JSON-lines record
        byte[] line = [.. AwJson.Serialize(receipt, _json), (byte)'\n'];
        await OwnerOnly.Append(path, line, cancellationToken).ConfigureAwait(false);
        return true;
    }

    // why: two processes may write the same receipt at once; an exclusive handle (flock on Unix) on the lock file is the one writer
    private static async ValueTask<FileStream> Lock(string path, CancellationToken cancellationToken)
    {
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

    private string FileOf(long repoId, int number) =>
        Path.Combine(_root, repoId.ToString(CultureInfo.InvariantCulture), number.ToString(CultureInfo.InvariantCulture) + ".jsonl");
}
