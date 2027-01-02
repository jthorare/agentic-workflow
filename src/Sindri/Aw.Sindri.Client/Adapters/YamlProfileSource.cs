using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Client.Adapters;

/// <summary>The live profile: a YAML file read through <see cref="YamlToJson"/> and AwJson, checked against the box's limits (<paramref name="box"/>, read each time: the cap can change).</summary>
internal sealed class YamlProfileSource(ClientPaths paths, JsonSerializerOptions options, Func<BoxLimits>? box = null) : IProfileSource
{
    public async ValueTask<Result<LoadedProfile>> Load(CancellationToken cancellationToken)
    {
        var path = paths.Profile;
        if (Directory.Exists(path))
        {
            return ProfileReading.DirectoryInTheWay(path);
        }

        if (!File.Exists(path))
        {
            return SindriErrors.ProfileMissing.With(
                $"{path} doesn't exist (fix: run 'sindri profile init', then 'sindri repo add <path>'; keys are in docs/csharp/sindri.md)");
        }

        string yaml;
        try
        {
            yaml = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException e)
        {
            return SindriErrors.ProfileUnreadable.With($"{path} can't be read: {e.Message} (fix: check the file's permissions, e.g. chmod 600 {path})");
        }
        catch (UnauthorizedAccessException e)
        {
            return SindriErrors.ProfileUnreadable.With($"{path} can't be read: {e.Message} (fix: check the file's permissions, e.g. chmod 600 {path})");
        }

        return YamlToJson.TryConvert(yaml, out var json) is { } problem
            ? SindriErrors.ProfileInvalid.With($"{path}: {problem} ({ProfileReading.Fix})")
            : ProfileReading.FromJson(json, path, options, box?.Invoke());
    }
}
