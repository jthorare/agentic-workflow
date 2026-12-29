using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Locks;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary><see cref="IWorkshopFiles"/> on disk. The file and each path in it are judged by their real place: one that leads out of the repo is refused.</summary>
internal sealed class FileWorkshopFiles : IWorkshopFiles
{
    private const int MaxBytes = 64 * 1024;

    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(WorkshopJsonContext.Default);

    public string Normal(string path) => RealPath.Normal(path);

    public ValueTask<Result<WorkshopPlan>> Read(string worktree, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Load(RealPath.Normal(worktree)));
    }

    private static Result<WorkshopPlan> Load(string root)
    {
        if (Place(root, WorkshopPlan.RelativePath) is not { } file)
        {
            return SindriErrors.WorkshopFileInvalid.With(WorkshopPlan.RelativePath + " leads out of the repo");
        }

        var bytes = Bytes(root, file);
        if (bytes.IsError)
        {
            return bytes.Error;
        }

        var read = AwJson.Deserialize<WorkshopFile>(bytes.Value, _json);
        var plan = read.IsError ? SindriErrors.WorkshopFileInvalid.With(read.Error.Message) : Checked(read.Value);
        return plan.IsError ? plan : Leaving(root, plan.Value) ?? plan;
    }

    private static Error? Leaving(string root, WorkshopPlan plan)
    {
        foreach (var step in plan.Steps)
        {
            var field = step.Dir is { } dir && Place(root, dir) is null ? "dir" : step.Settings is { } settings && Place(root, settings) is null ? "settings" : null;
            if (field is not null)
            {
                return SindriErrors.WorkshopFileInvalid.With($"step '{step.Name}' has a \"{field}\" that leads out of the repo");
            }
        }

        return null;
    }

    /// <summary>Where a path of the repo really is, or null when that is outside the repo or can't be found out. A part that isn't there yet counts as written.</summary>
    private static string? Place(string root, string path) =>
        RealPath.Of(Path.Combine(root, path)) is { } real && (string.Equals(real, root, StringComparison.Ordinal) || real.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) ? real : null;

    private static Result<byte[]> Bytes(string root, string file)
    {
        try
        {
            using var handle = Libc.OpenWithoutWaiting(file);
            if (RandomAccess.GetLength(handle) == 0)
            {
                return SindriErrors.WorkshopFileInvalid.With("the file is empty or isn't a plain file");
            }

            var bytes = new byte[MaxBytes + 1];   // one more than fits, so a file that is too large is seen without reading the rest
            var count = 0;
            while (count < bytes.Length && RandomAccess.Read(handle, bytes.AsSpan(count), count) is > 0 and var more)
            {
                count += more;
            }

            return count > MaxBytes ? SindriErrors.WorkshopFileInvalid.With("the file is larger than 64 KB") : Results.Success(bytes[..count]);
        }
        catch (FileNotFoundException)
        {
            return SindriErrors.WorkshopFileMissing.With("no " + WorkshopPlan.RelativePath + " in " + root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return SindriErrors.WorkshopFileInvalid.With("the file can't be read: " + e.Message);
        }
    }

    private static Result<WorkshopPlan> Checked(WorkshopFile file)
    {
        if (file.Version != 1)
        {
            return SindriErrors.WorkshopFileInvalid.With("\"version\" is 1");
        }

        var steps = new List<WorkshopStep>();
        foreach (var step in file.Steps)
        {
            if (step is null || step.Run.Any(static word => word is null))
            {
                return SindriErrors.WorkshopFileInvalid.With("a step or a word of \"run\" is null");
            }

            steps.Add(new WorkshopStep(step.Name, step.Kind, [.. step.Run.OfType<string>()], step.Dir, step.Ready, step.Settings, step.Open));
        }

        return WorkshopPlan.Create(steps);
    }
}
