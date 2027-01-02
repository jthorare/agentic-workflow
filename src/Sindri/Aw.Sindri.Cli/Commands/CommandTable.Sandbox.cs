namespace Aw.Sindri.Cli.Commands;

internal static partial class CommandTable
{
    /// <summary>'sindri sandbox learn off|denials|check|gh-read …'; any other sandbox verb is an unknown verb.</summary>
    private static async Task<int> Sandbox(string[] args, ControlPlaneClient client, Output output, CliServices services, CancellationToken ct)
    {
        return args switch
        {
            ["sandbox", "learn", "off", .. var rest] => await new SandboxLearnVerbs(client, output).Run(rest, ct).ConfigureAwait(false),
            ["sandbox", "check", .. var rest] => await new SandboxCheckVerb(client, output).Run(rest, ct).ConfigureAwait(false),
            ["sandbox", "denials", .. var rest] => await new SandboxDenialsVerb(client, output, services.Clock).Run(rest, ct).ConfigureAwait(false),
            ["sandbox", "gh-read", .. var rest] => await new SandboxGhReadVerb(client, output).Run(rest, ct).ConfigureAwait(false),
            _ => await UnknownVerb(args, output).ConfigureAwait(false),
        };
    }
}
