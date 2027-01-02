using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Workshop.Core;

namespace Aw.Workshop.Infrastructure;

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

    public async ValueTask<Result<WorkshopApproval?>> Find(WorkshopTarget target, string hash, WorkshopOrigin origin, CancellationToken cancellationToken)
    {
        var all = await Load(cancellationToken).ConfigureAwait(false);
        return all.IsError ? all.Error : Approvals(all.Value).FirstOrDefault(a => a.Covers(target, hash, origin));
    }

    public async ValueTask<Result<IReadOnlyList<WorkshopStep>?>> Previous(WorkshopTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        var all = await Load(cancellationToken).ConfigureAwait(false);
        if (all.IsError)
        {
            return all.Error;
        }

        var newest = Approvals(all.Value).LastOrDefault(a =>
            string.Equals(a.Repo, target.Repo, StringComparison.Ordinal) && string.Equals(a.Root, target.Root, StringComparison.Ordinal));
        var kept = all.Value.Steps?.FirstOrDefault(s => string.Equals(s?.Hash, newest?.Hash, StringComparison.Ordinal));
        return Results.Success(kept?.Steps);
    }

    public async ValueTask<Result<WorkshopApproval>> Keep(WorkshopApproval approval, IReadOnlyList<WorkshopStep> steps, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(approval);
        ArgumentNullException.ThrowIfNull(steps);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var all = await Load(cancellationToken).ConfigureAwait(false);
            if (all.IsError)
            {
                return all.Error;
            }

            if (Approvals(all.Value).FirstOrDefault(a => a with { At = approval.At, By = approval.By } == approval) is { } first)
            {
                return first;
            }

            OwnerOnly.EnsureDirectory(Path.GetDirectoryName(_file) ?? home);
            var keptSteps = (all.Value.Steps ?? [])
                .Where(s => !string.Equals(s?.Hash, approval.Hash, StringComparison.Ordinal))
                .Append(new WorkshopKeptSteps(approval.Hash, steps));
            OwnerOnly.WriteAtomically(_file, AwJson.Serialize(new WorkshopApprovalsFile([.. all.Value.Approvals, approval], [.. keptSteps]), _json));
            return approval;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return WorkshopErrors.WorkshopApprovalsUnusable.With($"{_file} can't be written: {e.Message}");
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private static IEnumerable<WorkshopApproval> Approvals(WorkshopApprovalsFile file) => file.Approvals.OfType<WorkshopApproval>();

    private async ValueTask<Result<WorkshopApprovalsFile>> Load(CancellationToken cancellationToken)
    {
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(_file, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return new WorkshopApprovalsFile([]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return WorkshopErrors.WorkshopApprovalsUnusable.With($"{_file} can't be read: {e.Message}");
        }

        var read = AwJson.Deserialize<WorkshopApprovalsFile>(bytes, _json);
        return read.IsError || read.Value.Approvals.Any(static a => a is null)
            ? WorkshopErrors.WorkshopApprovalsUnusable.With($"{_file} is damaged and was left as it is")
            : read.Value;
    }
}
