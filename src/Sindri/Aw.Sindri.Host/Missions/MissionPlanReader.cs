using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Packets.Core.Checks;
using Aw.Packets.Core.Model;
using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Host.Missions;

/// <summary>Reads a mission packet with the packet rules. It lives in Host because Features is at its project limit.</summary>
internal sealed class MissionPlanReader : IMissionPlanReader
{
    private const string TasksFile = "plan/tasks.json";
    private const string MissionPath = "plan/mission.json";
    private const string DecisionsFile = "plan/decisions.json";

    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(MissionPacketJsonContext.Default);

    public Result<ReadPacket> Read(IReadOnlyDictionary<string, string> planFiles, IReadOnlyList<string> repoFiles, IReadOnlyList<string> sharedFiles)
    {
        ArgumentNullException.ThrowIfNull(planFiles);
        var missing = new[] { TasksFile, MissionPath, DecisionsFile }.Where(f => !planFiles.ContainsKey(f)).ToList();
        if (missing.Count > 0)
        {
            return MissionRules.Refused($"The packet is missing {string.Join(", ", missing)}. An import needs {TasksFile}, {MissionPath} and {DecisionsFile}.");
        }

        var tasks = Parse<TaskPlan>(planFiles, TasksFile, "tasks.schema.json", static f => f.SchemaVersion);
        if (tasks.IsError)
        {
            return tasks.Error;
        }

        var mission = Parse<MissionFile>(planFiles, MissionPath, "mission.schema.json", static f => f.SchemaVersion);
        if (mission.IsError)
        {
            return mission.Error;
        }

        var decisions = Parse<MissionDecisionsFile>(planFiles, DecisionsFile, "mission-decisions.schema.json", static f => f.SchemaVersion);
        if (decisions.IsError)
        {
            return decisions.Error;
        }

        for (var index = 0; index < decisions.Value.Decisions.Count; index++)
        {
            var decision = decisions.Value.Decisions[index];
            if (decision is null || string.IsNullOrWhiteSpace(decision.Id) || string.IsNullOrWhiteSpace(decision.Text))
            {
                return MissionRules.Refused($"{DecisionsFile} is wrong at decisions[{index.ToString(CultureInfo.InvariantCulture)}]: id and text must be nonblank (schemas/packets/mission-decisions.schema.json).");
            }
        }

        return Build(tasks.Value, mission.Value, planFiles, repoFiles, sharedFiles);
    }

    private static Result<ReadPacket> Build(
        TaskPlan tasks,
        MissionFile mission,
        IReadOnlyDictionary<string, string> planFiles,
        IReadOnlyList<string> repoFiles,
        IReadOnlyList<string> sharedFiles)
    {
        if (tasks.Workstreams.Any(static w => w is null) || tasks.Tasks.Any(HasNullEntry))
        {
            return MissionRules.Refused($"{TasksFile} is wrong: list entries cannot be null (schemas/packets/tasks.schema.json).");
        }

        var failed = TaskPlanChecks.Run(tasks, repoFiles.ToHashSet(StringComparer.Ordinal), sharedFiles)
            .FirstOrDefault(static r => r.State == CheckState.Fail);
        var tasksJson = planFiles[TasksFile];
        return new ReadPacket(
            mission.Goal,
            [.. tasks.Tasks.Select(static t => new ReadStage(
                t.Id.Value,
                [.. t.Deps.Select(static d => d.Value)],
                [.. t.ProofOfCompletion?.Objective ?? []]))],
            mission.Cards,
            mission.MergeSuggest ?? new Dictionary<string, string>(StringComparer.Ordinal),
            tasksJson,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(tasksJson))),
            planFiles[DecisionsFile],
            failed is null ? null : new RuleFailure(failed.Rule, failed.Message, failed.Fix))
        {
            ProofCriteria = mission.ProofCriteria ?? [],
        };
    }

    private static bool HasNullEntry(PacketTask t) => t is null
        || t.WriteScope.Any(static path => path is null)
        || t.ReadSeeds.Any(static seed => seed is null)
        || t.Rules?.Any(static rule => rule is null) == true
        || t.Acceptance.Any(static a => a is null || a.Evidence.Any(static e => e is null))
        || HasNullProof(t.ProofOfCompletion);

    private static bool HasNullProof(ProofOfCompletion? proof) => proof is not null
        && (proof.Objective.Any(static o => o is null) || proof.Subjective?.Any(static s => s is null) == true);

    private static Result<T> Parse<T>(IReadOnlyDictionary<string, string> files, string file, string schema, Func<T, int> version)
    {
        var parsed = AwJson.Deserialize<T>(Encoding.UTF8.GetBytes(files[file]), _json);
        if (parsed.IsError)
        {
            return MissionRules.Refused($"{file} is wrong: {parsed.Error.Message} (schemas/packets/{schema})");
        }

        return version(parsed.Value) == 1 ? parsed : MissionRules.Refused($"{file} is wrong at schemaVersion: this build reads 1 (schemas/packets/{schema})");
    }
}
