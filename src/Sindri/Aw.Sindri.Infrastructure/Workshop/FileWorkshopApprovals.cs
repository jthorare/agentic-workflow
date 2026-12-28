using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>
/// The approvals in one owner-only file under Sindri's home ('&lt;home&gt;/workshop/approvals.json'), which every sandbox hides. A missing file has no approvals. A damaged one is refused and left as it is:
/// nothing counts as approved until a person looked at it.
/// </summary>
/// <param name="home">Sindri's home.</param>
internal sealed class FileWorkshopApprovals(string home) : IWorkshopApprovals, IDisposable
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(WorkshopJsonContext.Default, indented: true);

    private readonly string _file = Path.Combine(home, "workshop", "approvals.json");
    private readonly SemaphoreSlim _gate = new(1, 1);

    public void Dispose() => _gate.Dispose();

    public async ValueTask<Result<WorkshopApproval?>> Find(string repo, string root, string hash, CancellationToken cancellationToken)
    {
        var all = await Load(cancellationToken).ConfigureAwait(false);
        return all.IsError ? all.Error : Matching(all.Value, repo, root, hash);
    }

    public async ValueTask<Result<WorkshopApproval>> Keep(WorkshopApproval approval, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(approval);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var all = await Load(cancellationToken).ConfigureAwait(false);
            if (all.IsError)
            {
                return all.Error;
            }

            if (Matching(all.Value, approval.Repo, approval.Root, approval.Hash) is { } first)
            {
                return first;
            }

            OwnerOnly.EnsureDirectory(Path.GetDirectoryName(_file) ?? home);
            OwnerOnly.WriteAtomically(_file, AwJson.Serialize(new WorkshopApprovalsFile([.. all.Value, approval]), _json));
            return approval;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.WorkshopApprovalsUnusable.With($"{_file} can't be written: {e.Message}");
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private static WorkshopApproval? Matching(IReadOnlyList<WorkshopApproval> all, string repo, string root, string hash) =>
        all.FirstOrDefault(a => string.Equals(a.Repo, repo, StringComparison.Ordinal) && string.Equals(a.Root, root, StringComparison.Ordinal) && string.Equals(a.Hash, hash, StringComparison.Ordinal));

    private async ValueTask<Result<IReadOnlyList<WorkshopApproval>>> Load(CancellationToken cancellationToken)
    {
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(_file, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return Results.Success<IReadOnlyList<WorkshopApproval>>([]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.WorkshopApprovalsUnusable.With($"{_file} can't be read: {e.Message}");
        }

        var read = AwJson.Deserialize<WorkshopApprovalsFile>(bytes, _json);
        return read.IsError || read.Value.Approvals.Any(static a => a is null)
            ? SindriErrors.WorkshopApprovalsUnusable.With($"{_file} is damaged and was left as it is")
            : Results.Success<IReadOnlyList<WorkshopApproval>>([.. read.Value.Approvals.OfType<WorkshopApproval>()]);
    }
}
