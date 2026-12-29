using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>The records of open runs, one owner-only file each under '&lt;home&gt;/workshop/runs'.</summary>
/// <param name="home">Sindri's home.</param>
internal sealed class WorkshopRunRecords(string home)
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(WorkshopJsonContext.Default);

    private readonly string _folder = Path.Combine(home, "workshop", "runs");

    /// <summary>Writes a record in one step.</summary>
    /// <param name="record">The record.</param>
    internal void Write(WorkshopRunRecord record)
    {
        OwnerOnly.EnsureDirectory(Path.Combine(home, "workshop"));
        OwnerOnly.EnsureDirectory(_folder);
        OwnerOnly.WriteAtomically(PathOf(record.Id), AwJson.Serialize(record, _json));
    }

    /// <summary>Forgets a run that has ended.</summary>
    /// <param name="id">The run.</param>
    internal void Forget(string id) => _ = OwnerOnly.TryDelete(PathOf(id));

    /// <summary>Every record. The mark is the file's name, so even a damaged file still says what to look for.</summary>
    /// <returns>The records.</returns>
    internal IReadOnlyList<WorkshopRunRecord> Read()
    {
        if (!Directory.Exists(_folder))
        {
            return [];
        }

        return [.. Directory.EnumerateFiles(_folder, "*.json").Where(static f => WorkshopRunId.TryFrom(Path.GetFileNameWithoutExtension(f), out _)).Order(StringComparer.Ordinal).Select(One)];
    }

    private static WorkshopRunRecord One(string file)
    {
        var id = Path.GetFileNameWithoutExtension(file);
        try
        {
            var read = AwJson.Deserialize<WorkshopRunRecord>(File.ReadAllBytes(file), _json);
            if (read.IsSuccess && string.Equals(read.Value.Id, id, StringComparison.Ordinal))
            {
                return read.Value;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the name still says which mark to look for
        }

        return new WorkshopRunRecord(id, Boot: string.Empty, Repo: string.Empty, Worktree: string.Empty, DateTimeOffset.UnixEpoch, []);
    }

    private string PathOf(string id) => Path.Combine(_folder, id + ".json");
}
