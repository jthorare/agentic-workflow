using System.Text.Json;
using Aw.Evidence.Core;
using Aw.Evidence.Core.Files;
using Aw.Evidence.Core.Runs;
using Aw.Evidence.Core.Scripts;
using Aw.Kernel;
using Aw.Kernel.Json;

namespace Aw.Evidence.Features.RunScript;

/// <summary>The run's own files: the script it reads, and the summary and the Sindri pack it writes.</summary>
internal sealed class ScriptFiles(IRunFiles files, SindriPack pack, JsonSerializerOptions json)
{
    internal async ValueTask<Result<LoadedScript>> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var bytes = await files.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        return bytes.Bind(b => ScriptReader.Read(b, json).Match<Result<LoadedScript>>(
            script => new LoadedScript(script, ContentHash.Sha256Hex(b)),
            error => error with { Message = $"script {path}: {error.Message}" }));
    }

    // A typo'd --baseline is a bad input: say so before any lock, rather than skipping the compare after the whole run.
    // With --baseline-if-exists a picture that is not there is a new screen, and the run goes on without one.
    internal async ValueTask<Result<string?>> BaselineAsync(RunScriptRequest request, CancellationToken cancellationToken)
    {
        if (request.Baseline is not { } baseline)
        {
            return (string?)null;
        }

        var size = await files.SizeAsync(baseline, cancellationToken).ConfigureAwait(false);
        return size.IsSuccess ? baseline
            : request.BaselineMayBeMissing && size.Error.Kind == ErrorKind.NotFound ? (string?)null
            : size.Error with { Message = $"--baseline {baseline}: {size.Error.Message}" };
    }

    // A run that errors must not leave an earlier run's summary behind as if it were this run's evidence.
    internal async ValueTask<Result<Unit>> PrepareRunDirectoryAsync(string runDirectory, CancellationToken cancellationToken)
    {
        var created = await files.CreateDirectoryAsync(runDirectory, cancellationToken).ConfigureAwait(false);
        return created.IsError ? created : await files.DeleteAsync(RunPath.Combine(runDirectory, RunSummary.FileName), cancellationToken).ConfigureAwait(false);
    }

    internal async ValueTask<Result<Unit>> WriteSummaryAsync(RunScriptRequest request, RunSummary summary, CancellationToken cancellationToken)
    {
        var path = RunPath.Combine(request.RunDirectory, RunSummary.FileName);
        var written = await files.WriteAsync(path, AwJson.Serialize(summary, json), cancellationToken).ConfigureAwait(false);
        return written.IsSuccess && request.SindriPack is { } target
            ? await pack.AddAsync(target, summary, request.Baseline, cancellationToken).ConfigureAwait(false)
            : written;
    }
}
