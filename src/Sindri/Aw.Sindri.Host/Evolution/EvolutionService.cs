using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Host.Evolution;

/// <summary>The installed, read-only transcript scanner runs out of process. Only counts and opaque refs cross into the ledger.</summary>
internal sealed class EvolutionService(IProposalStore store, Func<string, string?> environment,
    Func<string, IEnumerable<string>?, ProcessStartInfo> startChild) : IScheduledService
{
    internal static string Worker => Path.Combine(AppContext.BaseDirectory, "aw-evolution");

    internal static BuiltInService Schedule { get; } = new(ServiceName.From("evolution"), new Cadence(TimeSpan.FromDays(1)),
        "Finds repeated handoffs, manual steps and missed helpers. Review with aw-evolution open.");

    public ServiceName Identity() => Schedule.Name;

    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        var existing = await store.List(state: null, cancellationToken).ConfigureAwait(false);
        if (existing.IsError)
        {
            return existing.Error;
        }

        var dismissed = existing.Value.Where(p => p.State == ProposalState.Rejected && p.Origin == "service:evolution").Select(p => p.Original.Target);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        try
        {
            var output = await Scan(string.Join(',', dismissed), timeout.Token).ConfigureAwait(false);
            return await Save(output, existing.Value, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SindriErrors.InvalidInput.With("Evolution exceeded three minutes. The next pass resumes from its last checkpoint.");
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or JsonException)
        {
            return SindriErrors.InvalidInput.With("Evolution could not read its local report. Check python3 and run aw-evolution scan.");
        }
    }

    private async Task<string> Scan(string dismissed, CancellationToken ct)
    {
        var info = startChild("python3", ["-I", Worker, "scan", "--service"]);
        info.UseShellExecute = false;
        info.RedirectStandardOutput = true;
        info.Environment["AW_EVOLUTION_DISMISSED"] = dismissed;
        foreach (var name in new[] { "HOME", "AW_STATE_DIR", "AW_SINDRI_HOME", "AW_TOOLKIT" })
        {
            info.Environment[name] = environment(name);
        }

        using var process = Process.Start(info) ?? throw new IOException("Evolution worker did not start.");
        try
        {
            var output = await process.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false);
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            return process.ExitCode == 0 ? output : throw new IOException("Evolution worker failed.");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    internal async ValueTask<Result<ScheduledResult>> Save(string output, IReadOnlyList<StoredProposal> existing, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(output);
        var count = 0;
        foreach (var item in document.RootElement.GetProperty("findings").EnumerateArray())
        {
            var proposal = Draft(item);
            if (existing.Any(p => p.Original.Target == proposal.Original.Target && (p.State == ProposalState.Rejected ||
                (p.Original.Evidence.SequenceEqual(proposal.Original.Evidence, StringComparer.Ordinal) && p.Original.Rationale == proposal.Original.Rationale))))
            {
                continue;
            }

            var saved = await store.Save(proposal, ct).ConfigureAwait(false);
            if (saved.IsError)
            {
                return saved.Error;
            }

            count++;
        }

        var status = document.RootElement.GetProperty("status").GetString();
        return new ScheduledResult(Idle: count == 0, string.Create(CultureInfo.InvariantCulture, $"{status} · {count} proposals updated"));
    }

    private static ProposalToSave Draft(JsonElement item)
    {
        string Field(string name) => item.GetProperty(name).GetString() ?? throw new JsonException();
        var evidence = item.GetProperty("evidence").EnumerateArray().Select(e => e.GetString() ?? throw new JsonException()).ToArray();
        var sources = evidence.Select(e => e.Split('#')[0]).Distinct(StringComparer.Ordinal).Select(s => new LeakSource(s, []));
        var change = new ProposalChange([Field("file")], Field("change"));
        var proposal = new Proposal(ProposalKind.Code, Field("target"), Field("title"), Field("why"), change, evidence);
        return new ProposalToSave(proposal, ProposalTier.Approval, [.. sources], "service:evolution");
    }
}
