using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Missions;

/// <summary>The import rules of a mission packet that are Sindri's own, and the one refusal code.</summary>
public static class MissionRules
{
    private const int MaxCardBytes = 64 * 1024;
    private const string MissionPath = "plan/mission.json";

    /// <summary>An import refusal.</summary>
    /// <param name="message">What is wrong and where.</param>
    /// <returns>SND-MISSION-015.</returns>
    public static Error Refused(string message) => new("SND-MISSION-015", ErrorKind.Invalid, message);

    /// <summary>Checks what a packet says and builds the plan.</summary>
    /// <param name="packet">The files as read.</param>
    /// <param name="planFiles">Packet-relative path to text, for the stage cards.</param>
    /// <returns>The plan, or the refusal.</returns>
    public static Result<MissionPlan> Check(ReadPacket packet, IReadOnlyDictionary<string, string> planFiles)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(planFiles);
        if (string.IsNullOrWhiteSpace(packet.Goal))
        {
            return Refused($"{MissionPath} is wrong at goal: it is blank.");
        }

        foreach (var (name, path) in packet.Cards)
        {
            if (!StageId.TryFrom(name, out _) || string.IsNullOrWhiteSpace(path))
            {
                return Refused($"{MissionPath} is wrong at cards.{name}: use a stage id and a nonblank card path.");
            }
        }

        foreach (var (name, suggestion) in packet.MergeSuggest)
        {
            if (!StageId.TryFrom(name, out _) || suggestion is not ("me" or "auto"))
            {
                return Refused($"{MissionPath} is wrong at mergeSuggest.{name}: use a stage id and \"me\" or \"auto\".");
            }
        }

        if (packet.Failure is { } failed)
        {
            var hint = string.Equals(failed.Rule, "PKT-SCOPE-002", StringComparison.Ordinal) ? " Or list the file in missions.sharedFiles." : "";
            return Refused($"{failed.Rule}: {failed.Message}. {failed.Fix}{hint}");
        }

        return Stages(packet, planFiles);
    }

    private static Error? Unproven(IReadOnlyList<MissionProofCriterion> criteria)
    {
        for (var index = 0; index < criteria.Count; index++)
        {
            if (criteria[index] is not { } said || string.IsNullOrWhiteSpace(said.Metric)
                || string.IsNullOrWhiteSpace(said.Baseline) || string.IsNullOrWhiteSpace(said.Target))
            {
                return Refused(string.Create(CultureInfo.InvariantCulture,
                    $"{MissionPath} is wrong at proofCriteria[{index}]: metric, baseline and target must be nonblank."));
            }
        }

        if (criteria.Any(static c => c is { Kind: MissionProofKind.Objective, Audit: null }))
        {
            return Unaudited(criteria);
        }

        return SindriErrors.MissionProofCriteriaMissing.With("No objective proof criterion "
            + $"(fix: add at least one objective before->after or invariant proof criterion to {MissionPath})");
    }

    private static Error? Unaudited(IReadOnlyList<MissionProofCriterion> criteria)
    {
        (MissionAuditPart Part, string Name)[] parts =
            [(MissionAuditPart.LiveDelivery, "liveDelivery"), (MissionAuditPart.Sprawl, "sprawl"), (MissionAuditPart.Performance, "performance")];
        var missing = parts.Where(p => !criteria.Any(c => c.Kind == MissionProofKind.Objective && c.Audit == p.Part)).Select(static p => p.Name).ToList();
        return missing.Count == 0
            ? null
            : SindriErrors.MissionAuditMissing.With($"{MissionPath} has no objective proofCriteria entry with audit {string.Join(", ", missing)} "
                + "(fix: run write_packet.py again, it adds all three)");
    }

    private static Result<MissionPlan> Stages(ReadPacket packet, IReadOnlyDictionary<string, string> planFiles)
    {
        var stages = new List<PlanStage>();
        foreach (var read in packet.Stages)
        {
            var stage = Stage(read, packet, planFiles);
            if (stage.IsError)
            {
                return stage.Error;
            }

            if (stages.Exists(s => s.Id == stage.Value.Id))
            {
                return Refused($"plan/tasks.json is wrong: two tasks share the id {stage.Value.Id.Value}.");
            }

            stages.Add(stage.Value);
        }

        if (Unproven(packet.ProofCriteria) is { } unproven)
        {
            return unproven;
        }

        return new MissionPlan(packet.Goal, [.. stages.OrderBy(static s => Number(s.Id))], packet.TasksJson, packet.TasksHash, packet.DecisionsJson)
        {
            ProofCriteria = packet.ProofCriteria,
        };
    }

    private static Result<PlanStage> Stage(ReadStage read, ReadPacket packet, IReadOnlyDictionary<string, string> planFiles)
    {
        var name = read.Stage;
        if (!StageId.TryFrom(name, out var id))
        {
            return Refused($"plan/tasks.json is wrong at {name}: a stage id is S1, S2 and so on.");
        }

        if (!packet.Cards.TryGetValue(name, out var path) || Leaves(path) || !planFiles.TryGetValue(path, out var card)
            || Encoding.UTF8.GetByteCount(card) > MaxCardBytes)
        {
            return Refused($"Stage {name} has no card. Set cards.{name} in {MissionPath} to a Markdown file of at most 64 KiB inside the packet.");
        }

        var suggest = packet.MergeSuggest.GetValueOrDefault(name, "me");

        if (read.ObjectiveProof.Count == 0 || read.ObjectiveProof.Any(string.IsNullOrWhiteSpace))
        {
            return Refused($"plan/tasks.json is wrong at {name}: proofOfCompletion.objective must declare at least one deterministic proof check.");
        }

        var needs = new List<StageId>();
        foreach (var need in read.Needs)
        {
            if (!StageId.TryFrom(need, out var needed))
            {
                return Refused($"plan/tasks.json is wrong at {name}: {need} is not a stage id.");
            }

            needs.Add(needed);
        }

        return new PlanStage(id, needs, card, suggest);
    }

    private static int Number(StageId id) => int.Parse(id.Value.AsSpan(1), CultureInfo.InvariantCulture);

    private static bool Leaves(string path) => path.StartsWith('/') || path.Split('/', '\\').Contains("..", StringComparer.Ordinal);
}
