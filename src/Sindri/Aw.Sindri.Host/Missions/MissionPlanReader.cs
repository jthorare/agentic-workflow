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
    private const int MaxCardBytes = 64 * 1024;

    private static readonly JsonSerializerOptions Json = AwJson.CreateOptions(MissionPacketJsonContext.Default);

    public Result<MissionPlan> Read(IReadOnlyDictionary<string, string> planFiles, IReadOnlyList<string> repoFiles, IReadOnlyList<string> sharedFiles)
    {
        ArgumentNullException.ThrowIfNull(planFiles);
        var missing = new[] { TasksFile, MissionPath, DecisionsFile }.Where(f => !planFiles.ContainsKey(f)).ToList();
        if (missing.Count > 0)
        {
            return Refused($"The packet is missing {string.Join(", ", missing)}. An import needs {TasksFile}, {MissionPath} and {DecisionsFile}.");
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

        if (string.IsNullOrWhiteSpace(mission.Value.Goal))
        {
            return Refused($"{MissionPath} is wrong at goal: it is blank.");
        }

        var failed = TaskPlanChecks.Run(tasks.Value, repoFiles.ToHashSet(StringComparer.Ordinal), sharedFiles)
            .FirstOrDefault(static r => r.State == CheckState.Fail);
        if (failed is not null)
        {
            var hint = string.Equals(failed.Rule, PacketRules.ScopeOverlap, StringComparison.Ordinal) ? " Or list the file in missions.sharedFiles." : "";
            return Refused($"{failed.Rule}: {failed.Message}. {failed.Fix}{hint}");
        }

        return Stages(planFiles, tasks.Value, mission.Value);
    }

    private static Result<MissionPlan> Stages(IReadOnlyDictionary<string, string> planFiles, TaskPlan tasks, MissionFile mission)
    {
        var stages = new List<PlanStage>();
        foreach (var task in tasks.Tasks.OrderBy(static t => Number(t.Id.Value)))
        {
            var id = task.Id.Value;
            if (Number(id) == int.MaxValue)
            {
                return Refused($"{TasksFile} is wrong at {id}: a stage id is S1, S2 and so on.");
            }

            if (!mission.Cards.TryGetValue(id, out var path) || Leaves(path) || !planFiles.TryGetValue(path, out var card)
                || Encoding.UTF8.GetByteCount(card) > MaxCardBytes)
            {
                return Refused($"Stage {id} has no card. Set cards.{id} in {MissionPath} to a Markdown file of at most 64 KiB inside the packet.");
            }

            var suggest = mission.MergeSuggest.GetValueOrDefault(id, "me");
            if (suggest is not ("me" or "auto"))
            {
                return Refused($"{MissionPath} is wrong at mergeSuggest.{id}: it is \"me\" or \"auto\".");
            }

            stages.Add(new PlanStage(id, [.. task.Deps.Select(static d => d.Value)], card, suggest));
        }

        var tasksJson = planFiles[TasksFile];
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(tasksJson)));
        return new MissionPlan(mission.Goal, stages, tasksJson, hash, planFiles[DecisionsFile]);
    }

    private static int Number(string id) =>
        id.Length is > 1 and < 8 && id[0] == 'S' && id[1] != '0' && id.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0
            ? int.Parse(id.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture)
            : int.MaxValue;

    private static bool Leaves(string path) => Path.IsPathRooted(path) || path.Split('/', '\\').Contains("..", StringComparer.Ordinal);

    private static Result<T> Parse<T>(IReadOnlyDictionary<string, string> files, string file, string schema, Func<T, int> version)
    {
        var parsed = AwJson.Deserialize<T>(Encoding.UTF8.GetBytes(files[file]), Json);
        if (parsed.IsError)
        {
            return Refused($"{file} is wrong: {parsed.Error.Message} (schemas/packets/{schema})");
        }

        return version(parsed.Value) == 1 ? parsed : Refused($"{file} is wrong at schemaVersion: this build reads 1 (schemas/packets/{schema})");
    }

    private static Error Refused(string message) => new("SND-MISSION-015", ErrorKind.Validation, message);
}
