using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Missions;

/// <summary>Pure rules tying a mission and its stages to a Linear milestone (issue 6110).</summary>
public static class MissionMilestoneRules
{
    private static readonly string[] _waitingTypes = ["unstarted", "backlog", "triage"];

    /// <summary>The prefix of a canonical milestone key.</summary>
    public const string KeyPrefix = "linear:milestone/";

    /// <summary>Parses a canonical milestone key or a plain Linear id.</summary>
    public static bool TryParseKey(string? value, out string rawKey)
    {
        var text = value?.Trim() ?? string.Empty;
        text = text.StartsWith(KeyPrefix, StringComparison.OrdinalIgnoreCase) ? text[KeyPrefix.Length..] : text;
        var valid = text.Length > 0 && !text.Any(static c => c is '/' or ':' || char.IsWhiteSpace(c));
        rawKey = valid ? text : string.Empty;
        return valid;
    }

    /// <summary>True when a Linear issue's title refers to a stage by its prefix or exact title.</summary>
    public static bool MatchesStage(StageId stage, string stageTitle, string issueTitle)
    {
        ArgumentNullException.ThrowIfNull(stageTitle);
        ArgumentNullException.ThrowIfNull(issueTitle);
        var title = issueTitle.Trim();
        var token = title.StartsWith('[') ? title[1..] : title;
        return title.Length > 0 && (string.Equals(title, stageTitle.Trim(), StringComparison.OrdinalIgnoreCase) || (token.StartsWith(stage.Value, StringComparison.OrdinalIgnoreCase) && (token.Length == stage.Value.Length || ": -·—])".Contains(token[stage.Value.Length], StringComparison.Ordinal))));
    }

    /// <summary>True when a Linear issue's state type disagrees with the stage's state in Sindri.</summary>
    public static bool IsStateDrifted(MissionStageState stageState, string? linearStateType) =>
        !string.IsNullOrWhiteSpace(linearStateType) && linearStateType.Trim() is var type && stageState switch
        {
            MissionStageState.Merged => !string.Equals(type, "completed", StringComparison.OrdinalIgnoreCase),
            MissionStageState.Waiting => !_waitingTypes.Contains(type, StringComparer.OrdinalIgnoreCase),
            _ => !string.Equals(type, "started", StringComparison.OrdinalIgnoreCase),
        };

    /// <summary>Attaches matching Linear milestone issues to their mission stages in stage order.</summary>
    public static IReadOnlyList<MissionStageRow> MatchStages(IReadOnlyList<MissionStageRow> stages, IReadOnlyList<MissionStageIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(stages);
        ArgumentNullException.ThrowIfNull(issues);
        var used = new HashSet<string>(StringComparer.Ordinal);
        return [.. stages.Select(stage => issues.FirstOrDefault(issue => !used.Contains(issue.Key) && MatchesStage(stage.Stage, stage.Title, issue.Title)) is { } found && used.Add(found.Key) ? stage with { Issue = found with { Drifted = IsStateDrifted(stage.State, found.StateType) } } : stage)];
    }
}
