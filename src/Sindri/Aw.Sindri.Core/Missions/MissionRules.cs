using System.Globalization;
using System.Text;
using Aw.Kernel;

namespace Aw.Sindri.Core.Missions;

/// <summary>The import rules of a mission packet that are Sindri's own, and the one refusal code.</summary>
public static class MissionRules
{
    private const int MaxCardBytes = 64 * 1024;
    private const string MissionPath = "plan/mission.json";

    /// <summary>An import refusal.</summary>
    /// <param name="message">What is wrong and where.</param>
    /// <returns>SND-MISSION-015.</returns>
    public static Error Refused(string message) => new("SND-MISSION-015", ErrorKind.Validation, message);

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

        if (packet.Failure is { } failed)
        {
            var hint = string.Equals(failed.Rule, "PKT-SCOPE-002", StringComparison.Ordinal) ? " Or list the file in missions.sharedFiles." : "";
            return Refused($"{failed.Rule}: {failed.Message}. {failed.Fix}{hint}");
        }

        var stages = new List<PlanStage>();
        foreach (var stage in packet.Stages.OrderBy(static s => Number(s.Id)))
        {
            var id = stage.Id;
            if (Number(id) == int.MaxValue)
            {
                return Refused($"plan/tasks.json is wrong at {id}: a stage id is S1, S2 and so on.");
            }

            if (!packet.Cards.TryGetValue(id, out var path) || Leaves(path) || !planFiles.TryGetValue(path, out var card)
                || Encoding.UTF8.GetByteCount(card) > MaxCardBytes)
            {
                return Refused($"Stage {id} has no card. Set cards.{id} in {MissionPath} to a Markdown file of at most 64 KiB inside the packet.");
            }

            var suggest = packet.MergeSuggest.GetValueOrDefault(id, "me");
            if (suggest is not ("me" or "auto"))
            {
                return Refused($"{MissionPath} is wrong at mergeSuggest.{id}: it is \"me\" or \"auto\".");
            }

            stages.Add(new PlanStage(id, stage.Deps, card, suggest));
        }

        return new MissionPlan(packet.Goal, stages, packet.TasksJson, packet.TasksHash, packet.DecisionsJson);
    }

    private static int Number(string id) =>
        id.Length is > 1 and < 8 && id[0] == 'S' && id[1] != '0' && id.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0
            ? int.Parse(id.AsSpan(1), CultureInfo.InvariantCulture)
            : int.MaxValue;

    private static bool Leaves(string path) => Path.IsPathRooted(path) || path.Split('/', '\\').Contains("..", StringComparer.Ordinal);
}
