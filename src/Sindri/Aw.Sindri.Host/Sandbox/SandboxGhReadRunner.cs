using SandboxGhReadResponse = Aw.Sindri.Contracts.Sandbox.Http.SandboxGhReadResponse;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Host.Sandbox;

/// <summary>
/// Executes strictly read-only `gh` commands on the host on behalf of a verified non-push sandbox launch.
/// Resolves the host's GitHub token in-process (never writing it into the sandbox) and scrubs stdout/stderr before returning.
/// </summary>
internal sealed class SandboxGhReadRunner(
    ILaunchSecretVerifier launches,
    IApprovedProfile approved,
    ISecretPointers secrets,
    IConnectionStore connections,
    IConnectionSecrets connectionSecrets,
    ITextScrubber scrubber,
    Func<string, IEnumerable<string>, IReadOnlyDictionary<string, string?>?, ProcessStartInfo> startProcess) : IService<SandboxGhReadRequest, SandboxGhReadResponse>
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);
    private const int MaxOutputChars = 2 * 1024 * 1024;
    private static readonly string[] _fallbackGhPaths = ["/opt/homebrew/bin/gh", "/usr/local/bin/gh", "/usr/bin/gh"];

    public async ValueTask<Result<SandboxGhReadResponse>> Handle(SandboxGhReadRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var verified = launches.Verify(request.Launch, request.Secret);
        if (verified.IsError)
        {
            return verified.Error;
        }

        var allowed = SandboxGhReadPolicy.Check(request.Args);
        if (allowed.IsError)
        {
            return allowed.Error;
        }

        var gh = LocateGh();
        if (gh is null)
        {
            return SindriErrors.ApiInternal.With("gh CLI was not found on the host PATH");
        }

        var token = await ResolveToken(cancellationToken).ConfigureAwait(false);
        return await Execute(gh, request.Args, request.WorkingDirectory, token, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<string?> ResolveToken(CancellationToken cancellationToken) =>
        await FromProfile(cancellationToken).ConfigureAwait(false) is { Length: > 0 } profileToken
            ? profileToken
            : await FromGitHubConnection(cancellationToken).ConfigureAwait(false);

    private async ValueTask<string?> FromProfile(CancellationToken cancellationToken)
    {
        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        var pointer = latest.IsSuccess ? ProfileTokenPointer(latest.Value?.Profile.Context) : null;
        if (string.IsNullOrWhiteSpace(pointer))
        {
            return null;
        }

        var resolved = SourceTokens.Look(pointer, secrets);
        return resolved is { IsSuccess: true, Value.Length: > 0 } ? resolved.Value.Trim() : null;
    }

    private static string? ProfileTokenPointer(JsonElement? context)
    {
        if (context is not { ValueKind: JsonValueKind.Object } root)
        {
            return null;
        }

        return TryObject(root, "sources", out var sources)
            && TryObject(sources, "github", out var github)
            && github.TryGetProperty("token", out var token)
            && token.ValueKind == JsonValueKind.String
            ? token.GetString()
            : null;
    }

    private static bool TryObject(JsonElement parent, string name, out JsonElement value) =>
        parent.TryGetProperty(name, out value) && value.ValueKind == JsonValueKind.Object;

    private async ValueTask<string?> FromGitHubConnection(CancellationToken cancellationToken)
    {
        var listed = await connections.List(cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return null;
        }

        foreach (var conn in listed.Value)
        {
            if (conn.Status != ConnectionStatus.Connected || !string.Equals(conn.Preset, "github", StringComparison.OrdinalIgnoreCase) || conn.SecretPointer is not { } pointer)
            {
                continue;
            }

            var read = connectionSecrets.Read(pointer);
            if (read.IsSuccess && !string.IsNullOrWhiteSpace(read.Value.AccessToken))
            {
                return read.Value.AccessToken.Trim();
            }
        }

        return null;
    }

    private async ValueTask<Result<SandboxGhReadResponse>> Execute(string gh, IReadOnlyList<string> args, string? workingDirectory, string? token, CancellationToken cancellationToken)
    {
        using var process = Process.Start(BuildStartInfo(gh, args, workingDirectory, token));
        if (process is null)
        {
            return SindriErrors.ApiInternal.With("failed to start host gh process");
        }

        process.StandardInput.Close();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_timeout);
        var stdoutTask = ReadCapped(process.StandardOutput, limit.Token);
        var stderrTask = ReadCapped(process.StandardError, limit.Token);
        try
        {
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            return SindriErrors.ApiInternal.With("gh read command timed out after 30s");
        }

        var stdout = ScrubOutput(await stdoutTask.ConfigureAwait(false), token);
        var stderr = ScrubOutput(await stderrTask.ConfigureAwait(false), token);
        return new SandboxGhReadResponse(process.ExitCode, stdout, stderr);
    }

    private ProcessStartInfo BuildStartInfo(string gh, IReadOnlyList<string> args, string? workingDirectory, string? token)
    {
        var extra = new Dictionary<string, string?>(StringComparer.Ordinal) { ["GH_PROMPT_DISABLED"] = "1" };
        if (!string.IsNullOrEmpty(token))
        {
            extra["GH_TOKEN"] = token;
        }

        var start = startProcess(gh, args, extra);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.RedirectStandardInput = true;
        start.StandardOutputEncoding = Encoding.UTF8;
        start.StandardErrorEncoding = Encoding.UTF8;
        if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
        {
            start.WorkingDirectory = workingDirectory;
        }

        return start;
    }

    private string ScrubOutput(string text, string? token)
    {
        var scrubbed = scrubber.Scrub(text);
        return !string.IsNullOrEmpty(token) && scrubbed.Contains(token, StringComparison.Ordinal)
            ? scrubbed.Replace(token, "[redacted]", StringComparison.Ordinal)
            : scrubbed;
    }

    private static async Task<string> ReadCapped(StreamReader reader, CancellationToken ct)
    {
        var sb = new StringBuilder();
        var buffer = new char[4096];
        while (sb.Length < MaxOutputChars)
        {
            var remaining = Math.Min(buffer.Length, MaxOutputChars - sb.Length);
            var read = await reader.ReadAsync(buffer.AsMemory(0, remaining), ct).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            _ = sb.Append(buffer, 0, read);
        }

        return sb.ToString();
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // already exited
        }
    }

    private static string? LocateGh()
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir, "gh");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return _fallbackGhPaths.FirstOrDefault(File.Exists);
    }
}
