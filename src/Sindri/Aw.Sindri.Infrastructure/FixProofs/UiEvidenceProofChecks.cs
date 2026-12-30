using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>
/// <see cref="IProofChecks"/> over 'ui-evidence run' (docs/csharp/evidence.md). The script is written to a new folder under Sindri's home for each run, and the folder goes when
/// the run was read. Only a summary of this very script, with no step that a model had to repair, counts as an answer.
/// </summary>
/// <param name="home">Sindri's home.</param>
/// <param name="binary">The ui-evidence binary, or null when none is known.</param>
/// <param name="runner">Runs it.</param>
/// <param name="scrubber">Takes secrets out of its error line.</param>
internal sealed class UiEvidenceProofChecks(ISindriHome home, string? binary, IToolRunner runner, ITextScrubber scrubber) : IProofChecks
{
    private const int MaxPicture = 8 * 1024 * 1024;
    private const int MaxReason = 300;
    private const string Prefix = "ui-evidence: ";
    private static readonly TimeSpan _lockWait = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(15);

    public async ValueTask<ProofCheckRun> Run(string script, Uri address, string commit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(address);
        if (binary is null)
        {
            return Silent("ui-evidence is not installed beside Sindri");
        }

        var folder = Path.Combine(home.Path, "proofs", "runs", Guid.NewGuid().ToString("N"));
        try
        {
            OwnerOnly.EnsureDirectory(folder);
            var file = Path.Combine(folder, "check.json");
            await File.WriteAllTextAsync(file, script, cancellationToken).ConfigureAwait(false);
            var output = Path.Combine(folder, "run");
            string[] arguments = ["run", file, output, "--app-build", commit, "--host", address.GetLeftPart(UriPartial.Authority), "--lock-timeout", ((int)_lockWait.TotalSeconds).ToString(CultureInfo.InvariantCulture)];

            // why: a judge that repairs a step's target would change the check; a name that leads nowhere leaves ui-evidence without one
            var noJudge = new Dictionary<string, string?>(StringComparer.Ordinal) { ["AW_JUDGE_BIN"] = Path.Combine(folder, "no-judge") };
            var run = await Task.Run(() => runner.Run(binary, arguments, _timeout, new ToolRunOptions(Environment: noJudge), cancellationToken), CancellationToken.None).ConfigureAwait(false);   // the runner blocks until the tool ends, and kills it on cancel
            cancellationToken.ThrowIfCancellationRequested();
            return run is { Outcome: ToolOutcome.Exited, ExitCode: 0 or 2 } ? await Read(output, script, cancellationToken).ConfigureAwait(false) : Silent(Why(run));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return Silent("the run's result can't be read");
        }
        finally
        {
            Remove(folder);
        }
    }

    private static ProofCheckRun Silent(string reason) => new(ProofAnswer.Unknown, reason, Picture: null);

    private static async ValueTask<ProofCheckRun> Read(string output, string script, CancellationToken cancellationToken)
    {
        using var summary = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(output, "summary.json"), cancellationToken).ConfigureAwait(false));
        var root = summary.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !string.Equals(Text(root, "scriptSha256"), FrozenProofCheck.HashOf(script), StringComparison.OrdinalIgnoreCase))
        {
            return Silent("the run was not of this check");
        }

        if (Items(root, "invocations").Any(static i => string.Equals(Text(i, "phase"), "selector-repair", StringComparison.Ordinal)))
        {
            return Silent("a model had to guess a step's target");
        }

        var steps = Items(root, "steps").Select(static s => (Step: new ProofStep(Text(s, "viewport") ?? string.Empty, Number(s, "index"), Text(s, "action") ?? string.Empty, Text(s, "status") ?? string.Empty) { PageProblem = PageProblem(s) }, Shot: Text(s, "screenshot"))).ToList();
        var (answer, reason) = ProofRules.Read([.. steps.Select(static s => s.Step)]);
        var shot = steps.Find(static s => s.Step.PageProblem is not null || !string.Equals(s.Step.Status, "passed", StringComparison.Ordinal)).Shot ?? steps.LastOrDefault().Shot;
        return new ProofCheckRun(answer, reason, await Picture(output, shot, cancellationToken).ConfigureAwait(false));
    }

    // why a missing status is a problem: a ui-evidence that doesn't report it would let an error page pass for the app
    private static string? PageProblem(JsonElement step) => Text(step, "pageProblem") ?? Number(step, "pageStatus") switch
    {
        0 => "ui-evidence doesn't say what the page answered",
        >= 200 and < 400 => null,
        var code => string.Create(CultureInfo.InvariantCulture, $"the page answered {code}"),
    };

    // why only the file's name: the picture has to come from this run's own folder
    private static async ValueTask<ReadOnlyMemory<byte>?> Picture(string output, string? shot, CancellationToken cancellationToken)
    {
        var file = shot is null ? null : new FileInfo(Path.Combine(output, Path.GetFileName(shot)));
        if (file is not { Exists: true, LinkTarget: null, Length: > 0 and <= MaxPicture })
        {
            return null;
        }

        return new ReadOnlyMemory<byte>(await File.ReadAllBytesAsync(file.FullName, cancellationToken).ConfigureAwait(false));
    }

    private static IEnumerable<JsonElement> Items(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Where(static i => i.ValueKind == JsonValueKind.Object) : [];

    private static string? Text(JsonElement owner, string name) => owner.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int Number(JsonElement owner, string name) => owner.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;

    private static void Remove(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // why: the answer is read by now; a folder that stays costs only disk
        }
    }

    private string Why(ToolRun run) =>
        run.Outcome == ToolOutcome.Missing ? "ui-evidence is not installed beside Sindri"
        : run.Outcome == ToolOutcome.TimedOut ? "the check did not end in time"
        : run.ExitCode == 75 ? "another browser check held this computer for too long"
        : Line(run.Error) ?? string.Create(CultureInfo.InvariantCulture, $"ui-evidence ended with {run.ExitCode}");

    private string? Line(string error)
    {
        var line = error.Split('\n').Select(static l => l.Trim()).LastOrDefault(static l => l.StartsWith(Prefix, StringComparison.Ordinal) && !l.Contains("waiting on lock", StringComparison.Ordinal));
        var said = line is null ? null : scrubber.Scrub(line[Prefix.Length..]);
        return said is { Length: > MaxReason } ? said[..MaxReason] + "…" : said;
    }
}
