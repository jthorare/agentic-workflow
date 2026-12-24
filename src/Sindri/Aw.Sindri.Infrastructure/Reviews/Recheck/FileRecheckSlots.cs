using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Reviews.Recheck;

namespace Aw.Sindri.Infrastructure.Reviews.Recheck;

/// <summary>
/// The recheck slots as owner-only JSON files under the Sindri home, one per key, named by the key's sha256 (issue 5222, PR 14).
/// A replace holds an exclusive lock file across processes, reads the stored slot, and writes atomically only when it still
/// equals the slot the caller read.
/// </summary>
internal sealed class FileRecheckSlots(ISindriHome home, TimeSpan? lockWait = null) : IRecheckSlots, IDisposable
{
    private readonly TimeSpan _lockWait = lockWait ?? TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(RecheckJsonContext.Default);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _folder = Path.Combine(home.Path, "reviews", "recheck", "slots");

    public void Dispose() => _gate.Dispose();

    public async ValueTask<Result<RecheckSlot>> Read(RecheckKey key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        try
        {
            return await Load(key, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.RecheckSlotUnreadable.With(e.Message);
        }
    }

    public async ValueTask<Result<bool>> Replace(RecheckSlot expected, RecheckSlot next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(next);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            OwnerOnly.EnsureDirectory(_folder);
            var held = await Lock(cancellationToken).ConfigureAwait(false);
            await using (held.ConfigureAwait(false))
            {
                var stored = await Load(expected.Key, cancellationToken).ConfigureAwait(false);
                if (stored.IsError || !stored.Value.Matches(expected))
                {
                    return stored.IsError ? stored.Error : false;
                }

                OwnerOnly.WriteAtomically(PathOf(next.Key), AwJson.Serialize(next, _json));
                return true;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.RecheckSlotUnreadable.With(e.Message);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async ValueTask<Result<RecheckSlot>> Load(RecheckKey key, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        if (!File.Exists(path))
        {
            return RecheckSlot.Empty(key);
        }

        var read = AwJson.Deserialize<RecheckSlot>(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false), _json);
        return read.IsSuccess && read.Value.Key == key ? read.Value : SindriErrors.RecheckSlotUnreadable.With(path);
    }

    private string PathOf(RecheckKey key) =>
        Path.Combine(_folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key.Value))) + ".json");

    // why: two processes may replace one key at once; an exclusive handle on a lock file makes read-compare-write one step.
    // It retries every 20 ms up to the deadline (5 s by default), then gives up with an IOException, so a stuck holder never
    // hangs a replace: the caller gets SND-RECHECK-006 and records nothing.
    private async ValueTask<FileStream> Lock(CancellationToken cancellationToken)
    {
        var path = Path.Combine(_folder, "slots.lock");
        var step = TimeSpan.FromMilliseconds(20);
        for (var waited = TimeSpan.Zero; ; waited += step)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (File.Exists(path) && waited < _lockWait)
            {
                await Task.Delay(step, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
