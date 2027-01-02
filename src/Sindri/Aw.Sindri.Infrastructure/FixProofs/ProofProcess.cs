using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>Starts a board's proof command without a shell and with a short list of variables.</summary>
/// <param name="runner">Starts processes.</param>
/// <param name="scrubber">Takes secrets out of what a failed command printed.</param>
/// <param name="environment">This process's environment.</param>
internal sealed class ProofProcess(IToolRunner runner, ITextScrubber scrubber, Func<IReadOnlyDictionary<string, string>>? environment = null)
{
    private const int ErrorShown = 1024;

    private const int ErrorRead = 4096;

    // how long after the command's own limit its output may take to close: a child it left behind can hold the pipes
    private static readonly TimeSpan _grace = TimeSpan.FromSeconds(30);

    private static readonly string[] _kept =
        ["PATH", "HOME", "USER", "LOGNAME", "LANG", "LC_ALL", "TMPDIR", "TZ", "DOTNET_ROOT", "SSL_CERT_FILE", "SSL_CERT_DIR"];

    /// <summary>Runs the command to its end.</summary>
    /// <param name="ask">The run.</param>
    /// <param name="start">What to start, and where.</param>
    /// <param name="limit">How long it may take.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <returns>How it ended, or SND-PROOF-011.</returns>
    internal async ValueTask<Result<ToolRun>> Run(ProofCommandAsk ask, ProofStart start, TimeSpan limit, CancellationToken cancellationToken)
    {
        var options = new ToolRunOptions(
            Environment: Variables(ask, start.Variables), WorkingDirectory: start.Folder,
            StandardOutputTail: StdoutOutcomeParser.MaxCharacters, StandardErrorTail: ErrorRead);
        ToolRun run;
        try
        {
            run = await Task.Run(() => runner.Run(start.Program, start.Arguments, limit, options, cancellationToken), cancellationToken)
                .WaitAsync(limit + _grace, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            run = ToolRun.TimedOut;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return run.Outcome switch
        {
            ToolOutcome.Exited => run,
            ToolOutcome.TimedOut => SindriErrors.ProofToolError.With(string.Create(CultureInfo.InvariantCulture,
                $"The proof command ran longer than {limit.TotalSeconds:0} s and was stopped")),
            ToolOutcome.Missing => SindriErrors.ProofToolError.With($"The program '{ask.Config.Command[0]}' of the proof command was not found"),
            ToolOutcome.Cancelled or _ => SindriErrors.ProofToolError.With("The proof command was stopped before it ended"),
        };
    }

    /// <summary>What a run printed, fit to show.</summary>
    /// <param name="run">The run.</param>
    /// <returns>Standard output, scrubbed when the command failed, and the end of standard error.</returns>
    internal (string Output, string Complaint) Said(ToolRun run)
    {
        // why in this order: a cut before the scrub could leave half a secret
        var error = SafeText.Escape(scrubber.Scrub(run.Error)).Trim();
        // why only then: the outcomes of a proof are scrubbed field by field when they are recorded
        return (run.ExitCode == 0 ? run.Output : scrubber.Scrub(run.Output), error.Length <= ErrorShown ? error : error[^ErrorShown..]);
    }

    // every variable of this process but the kept and the named ones is taken out, so no token reaches code from a pull request
    private Dictionary<string, string?> Variables(ProofCommandAsk ask, IReadOnlyDictionary<string, string> own)
    {
        var variables = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var name in environment?.Invoke().Keys ?? Environment.GetEnvironmentVariables().Keys.Cast<string>())
        {
            if (!_kept.Contains(name, StringComparer.Ordinal) && ask.Config.AllowedEnvKeys?.Contains(name, StringComparer.Ordinal) != true)
            {
                variables[name] = null;
            }
        }

        variables["SINDRI_PROOF_CARD"] = ask.Card.Value;
        variables["SINDRI_PROOF_HEAD"] = ask.Head;
        variables["SINDRI_PROOF_POLICY"] = ask.Policy == ProofPolicyMode.MetricDelta ? "metricDelta" : "invariantOnly";
        variables["GIT_TERMINAL_PROMPT"] = "0";
        // why: a build server that outlives the command would hold its output open
        variables["MSBUILDDISABLENODEREUSE"] = "1";
        variables["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        foreach (var (name, value) in own)
        {
            variables[name] = value;
        }

        return variables;
    }
}
