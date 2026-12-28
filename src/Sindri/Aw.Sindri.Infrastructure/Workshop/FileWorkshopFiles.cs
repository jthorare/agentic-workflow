using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary><see cref="IWorkshopFiles"/> on disk.</summary>
internal sealed class FileWorkshopFiles : IWorkshopFiles
{
    private const int MaxBytes = 64 * 1024;

    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(WorkshopJsonContext.Default);

    public string Normal(string path) => RealPath.Normal(path);

    public async ValueTask<Result<WorkshopPlan>> Read(string worktree, CancellationToken cancellationToken)
    {
        byte[] bytes;
        try
        {
            var file = new FileInfo(Path.Combine(worktree, WorkshopPlan.RelativePath));
            if (file is { Exists: true, Length: > MaxBytes })
            {
                return SindriErrors.WorkshopFileInvalid.With("the file is larger than 64 KB");
            }

            bytes = await File.ReadAllBytesAsync(file.FullName, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return SindriErrors.WorkshopFileMissing.With("no " + WorkshopPlan.RelativePath + " in " + worktree);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.WorkshopFileInvalid.With("the file can't be read: " + e.Message);
        }

        var read = AwJson.Deserialize<WorkshopFile>(bytes, _json);
        return read.IsError ? SindriErrors.WorkshopFileInvalid.With(read.Error.Message) : Checked(read.Value);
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
