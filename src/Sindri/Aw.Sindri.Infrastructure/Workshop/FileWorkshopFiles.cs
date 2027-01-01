using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary><see cref="IWorkshopFiles"/> on disk. Checks 'process-compose.yaml' / '.yml' before '.agentic-workflow/workshop.json'. Paths leaving the repo are refused.</summary>
internal sealed class FileWorkshopFiles : IWorkshopFiles
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(WorkshopJsonContext.Default);

    public string Normal(string path) => RealPath.Normal(path);

    public ValueTask<Result<WorkshopPlan>> Read(string worktree, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Load(RealPath.Normal(worktree)));
    }

    private static Result<WorkshopPlan> Load(string root)
    {
        var compose = TryLoadCompose(root);
        if (compose.IsError)
        {
            return compose.Error;
        }

        if (compose.Value is { } composeSteps)
        {
            return Finalize(root, composeSteps);
        }

        return LoadJson(root);
    }

    private static Result<IReadOnlyList<WorkshopStep>?> TryLoadCompose(string root)
    {
        foreach (var name in ProcessComposeParser.FileNames)
        {
            if (WorkshopPlace.Of(root, name) is not { } file)
            {
                return SindriErrors.WorkshopFileInvalid.With(name + " leads out of the repo");
            }

            var bytes = Bytes(root, file, name);
            if (bytes.IsError)
            {
                if (string.Equals(bytes.Error.Code, SindriErrors.WorkshopFileMissing.Code, StringComparison.Ordinal))
                {
                    continue;
                }

                return bytes.Error;
            }

            var text = Encoding.UTF8.GetString(bytes.Value);
            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                text = text[1..];
            }

            var parsed = ProcessComposeParser.Parse(text);
            if (parsed.IsError || parsed.Value is not null)
            {
                return parsed;
            }
        }

        return Results.Success<IReadOnlyList<WorkshopStep>?>(value: null);
    }

    private static Result<WorkshopPlan> LoadJson(string root)
    {
        if (WorkshopPlace.Of(root, WorkshopPlan.RelativePath) is not { } file)
        {
            return SindriErrors.WorkshopFileInvalid.With(WorkshopPlan.RelativePath + " leads out of the repo");
        }

        var bytes = Bytes(root, file, WorkshopPlan.RelativePath);
        if (bytes.IsError)
        {
            return bytes.Error;
        }

        var read = AwJson.Deserialize<WorkshopFile>(bytes.Value, _json);
        var steps = read.IsError ? SindriErrors.WorkshopFileInvalid.With(read.Error.Message) : CheckedSteps(read.Value);
        return steps.IsError ? steps.Error : Finalize(root, steps.Value);
    }

    private static Result<WorkshopPlan> Finalize(string root, IReadOnlyList<WorkshopStep> steps)
    {
        var plan = WorkshopPlan.Create(steps);
        if (plan.IsError)
        {
            return plan;
        }

        if (Leaving(root, plan.Value) is { } leaving)
        {
            return leaving;
        }

        var settings = new List<WorkshopSettingsFile>();
        foreach (var named in plan.Value.SettingsFiles)
        {
            var one = WorkshopSettings.Read(root, named.Path);
            if (one.IsError)
            {
                return one.Error;
            }

            settings.Add(one.Value);
        }

        return WorkshopPlan.Create(plan.Value.Steps, settings);
    }

    private static Error? Leaving(string root, WorkshopPlan plan)
    {
        foreach (var step in plan.Steps)
        {
            var field = step.Dir is { } dir && WorkshopPlace.Of(root, dir) is null ? "dir" : step.Settings is { } settings && WorkshopPlace.Of(root, settings) is null ? "settings" : null;
            if (field is not null)
            {
                return SindriErrors.WorkshopFileInvalid.With($"step '{step.Name}' has a \"{field}\" that leads out of the repo");
            }
        }

        return null;
    }

    private static Result<byte[]> Bytes(string root, string file, string relative)
    {
        try
        {
            var bytes = WorkshopPlace.Bytes(file);
            return bytes.Length == 0 ? SindriErrors.WorkshopFileInvalid.With("the file is empty or isn't a plain file")
                : bytes.Length > WorkshopPlace.MaxBytes ? SindriErrors.WorkshopFileInvalid.With("the file is larger than 64 KB")
                : Results.Success(bytes);
        }
        catch (FileNotFoundException)
        {
            return SindriErrors.WorkshopFileMissing.With("no " + relative + " in " + root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return SindriErrors.WorkshopFileInvalid.With("the file can't be read: " + e.Message);
        }
    }

    private static Result<IReadOnlyList<WorkshopStep>> CheckedSteps(WorkshopFile file)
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

        return steps;
    }
}
