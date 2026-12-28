using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.ProofFiles;
using Aw.Sindri.Features.AttachArtifact;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri artifact attach --pr &lt;number|link&gt; [--repo owner/name] &lt;file&gt;... [--json]' (control plane hardening PR 6): reads the files, sends them to serve, which sanitizes them and posts one
/// marker-keyed comment on the pull request (a second run of the same files posts nothing). Never starts serve. Exit 0 posted or already posted, 1 serve not running, 2 refused or bad arguments.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where answers go.</param>
/// <param name="ensureRunning">Checks serve is up (never launches it here).</param>
internal sealed class ArtifactVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning)
{
    internal const string Usage = "artifact attach --pr <number|link> [--repo owner/name] <file>... [--json]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        if (Parse(args) is not { } parsed)
        {
            return await output.Error(SindriErrors.InvalidInput.With($"'artifact {string.Join(' ', args)}' isn't an artifact command: {Usage}")).ConfigureAwait(false);
        }

        var files = await Read(parsed.Files, ct).ConfigureAwait(false);
        if (files.IsError)
        {
            return await output.Error(files.Error).ConfigureAwait(false);
        }

        if (await ensureRunning(false, ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var sent = await client.Post<AttachArtifactRequest, AttachArtifactResponse>("/sindri/artifacts/attach", new AttachArtifactRequest(parsed.Pr, parsed.Repo, files.Value), ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        return parsed.Json ? await output.Raw(sent.Value.Body, 0).ConfigureAwait(false) : await output.Text(Text(sent.Value.Value), 0).ConfigureAwait(false);
    }

    private static (string Pr, string? Repo, List<string> Files, bool Json)? Parse(string[] args)
    {
        if (args is not ["attach", .. var rest])
        {
            return null;
        }

        string? pr = null, repo = null;
        var files = new List<string>();
        var json = false;
        for (var i = 0; i < rest.Length; i++)
        {
            switch (rest[i])
            {
                case "--json":
                    json = true;
                    break;
                case "--pr" when i + 1 < rest.Length:
                    pr = rest[++i];
                    break;
                case "--repo" when i + 1 < rest.Length:
                    repo = rest[++i];
                    break;
                case var flag when flag.StartsWith('-'):
                    return null;
                default:
                    files.Add(rest[i]);
                    break;
            }
        }

        return pr is null || files.Count == 0 ? null : (pr, repo, files, json);
    }

    private static async Task<Result<IReadOnlyList<AttachedFile>>> Read(List<string> paths, CancellationToken ct)
    {
        var files = new List<AttachedFile>(paths.Count);
        foreach (var path in paths)
        {
            try
            {
                // why: the size is read before the bytes, so a huge file is refused without loading it
                if (new FileInfo(path).Length > ArtifactSanitizer.MaxBytes)
                {
                    return SindriErrors.InvalidInput.With($"{path} is over {ArtifactSanitizer.MaxBytes} bytes (fix: attach a smaller file)");
                }

                files.Add(new AttachedFile(Path.GetFileName(path), Convert.ToBase64String(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false))));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return SindriErrors.InvalidInput.With($"can't read {path}: {ex.Message}");
            }
        }

        return files;
    }

    private static string Text(AttachArtifactResponse answer)
    {
        var head = answer.Posted ? "posted" : "already posted";
        var lines = answer.Files.Select(static f => string.Create(CultureInfo.InvariantCulture, $"  {f.Name} ({f.Kind}, {f.Size} bytes, sha256 {f.Sha256[..12]}{(f.Inlined ? ", embedded" : "")})"));
        return $"proofs {head}: {answer.Link}\n{string.Join('\n', lines)}\n";
    }
}
