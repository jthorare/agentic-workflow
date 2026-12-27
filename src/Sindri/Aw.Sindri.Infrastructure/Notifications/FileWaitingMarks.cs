using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.WaitingNotices;

namespace Aw.Sindri.Infrastructure.Notifications;

/// <summary>
/// The told marks, one per line in '$AW_SINDRI_HOME/waiting-told.txt', read once and appended to. A mark is written before anything is told, so a crash
/// loses a banner and never shows one twice; the row stays in Needs You.
/// </summary>
/// <param name="settings">The home.</param>
internal sealed class FileWaitingMarks(SindriSettings settings) : IWaitingMarks, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private HashSet<string>? _told;

    private readonly string _path = Path.Combine(settings.Home, "waiting-told.txt");

    public void Dispose() => _gate.Dispose();

    public async ValueTask<Result<IReadOnlyList<string>>> Claim(IReadOnlyList<string> marks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(marks);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _told ??= File.Exists(_path)
                ? new HashSet<string>(await File.ReadAllLinesAsync(_path, cancellationToken).ConfigureAwait(false), StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            string[] fresh = [.. marks.Distinct(StringComparer.Ordinal).Where(m => !_told.Contains(m))];
            if (fresh.Length > 0)
            {
                OwnerOnly.EnsureDirectory(settings.Home);
                await OwnerOnly.Append(_path, Encoding.UTF8.GetBytes(string.Concat(fresh.Select(static m => m + "\n"))), cancellationToken).ConfigureAwait(false);
                _told.UnionWith(fresh);
            }

            return fresh;
        }
        finally
        {
            _ = _gate.Release();
        }
    }
}
