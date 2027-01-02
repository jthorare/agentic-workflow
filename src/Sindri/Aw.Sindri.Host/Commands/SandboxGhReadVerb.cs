using Aw.Sindri.Contracts.Sandbox.Http;
using Aw.Sindri.Host.Sandbox;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri sandbox gh-read [--] &lt;gh args...&gt;': invoked by the non-push sandbox `shims/gh` wrapper.
/// Forwards strictly read-only `gh` arguments to Sindri on the host using the launch's proof (`AW_SINDRI_LAUNCH_SECRET`)
/// so no GitHub token ever enters a non-push sandbox.
/// </summary>
internal sealed class SandboxGhReadVerb(ControlPlaneClient client, Output output)
{
    private const string SecretVariable = "AW_SINDRI_LAUNCH_SECRET";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        var secret = Environment.GetEnvironmentVariable(SecretVariable);
        if (string.IsNullOrWhiteSpace(secret))
        {
            await output.OnStandardError().Out.WriteLineAsync("gh: read-only sandbox proxy requires AW_SINDRI_LAUNCH_SECRET").ConfigureAwait(false);
            return 1;
        }

        var ghArgs = args.Length > 0 && string.Equals(args[0], "--", StringComparison.Ordinal) ? args[1..] : args;
        var body = new SandboxGhReadBody(ghArgs, Directory.GetCurrentDirectory());
        var answer = await client.PostProven<SandboxGhReadBody, SandboxGhReadResponse>("/sindri/sandbox/gh-read", body, secret, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            await output.OnStandardError().Out.WriteLineAsync(answer.Error.Message).ConfigureAwait(false);
            return 1;
        }

        var response = answer.Value.Value;
        if (response.Stdout.Length > 0)
        {
            await output.Out.WriteAsync(response.Stdout).ConfigureAwait(false);
        }

        if (response.Stderr.Length > 0)
        {
            await output.OnStandardError().Out.WriteAsync(response.Stderr).ConfigureAwait(false);
        }

        return response.ExitCode;
    }
}
