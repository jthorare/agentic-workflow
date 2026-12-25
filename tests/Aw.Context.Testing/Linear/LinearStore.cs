using System.Globalization;

namespace Aw.Context.Testing.Linear;

/// <summary>The state of the fake Linear: its rows, issues, comments and attachments, a clock that moves one second per call and an id counter. Not thread-safe: <see cref="FakeLinear"/> holds its lock around every use.</summary>
internal sealed class LinearStore
{
    // why: Linear always dates a project; the list and 'project(id:)' give a seeded one the same time
    public const string SeededProjectAt = "2026-01-01T00:00:00.000Z";

    private static readonly DateTimeOffset _epoch = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal);
    private int _tick;
    private int _ids;

    public List<LinearRow> Teams { get; } = [];

    public List<LinearRow> States { get; } = [];

    public List<LinearRow> Members { get; } = [];

    public List<LinearRow> Labels { get; } = [];

    public List<LinearRow> Cycles { get; } = [];

    public List<LinearRow> Projects { get; } = [];

    /// <summary>What a project mutation wrote, by project id; a seeded project nobody wrote has only its row in <see cref="Projects"/>.</summary>
    public Dictionary<string, FakeLinearProject> WrittenProjects { get; } = new(StringComparer.Ordinal);

    public List<FakeLinearProjectUpdate> ProjectUpdates { get; } = [];

    public List<FakeLinearMilestone> Milestones { get; } = [];

    public List<FakeLinearIssue> Issues { get; } = [];

    public List<FakeLinearComment> Comments { get; } = [];

    public List<FakeLinearAttachment> Attachments { get; } = [];

    /// <summary>Old identifier to issue id, for an issue that moved to another team.</summary>
    public Dictionary<string, string> Aliases { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? LastWrittenIssue { get; set; }

    /// <summary>The workspace's URL key, 'linear.app/&lt;key&gt;'.</summary>
    public string UrlKey { get; set; } = "fixture";

    public LinearRow Viewer => Members[0];

    public string NewId() => new Guid(++_ids, 0, 0x4000, [0x80, 0, 0, 0, 0, 0, 0, 1]).ToString();

    public string Now() => _epoch.AddSeconds(++_tick).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public string NextIdentifier(string teamKey)
    {
        var number = _numbers.GetValueOrDefault(teamKey) + 1;
        _numbers[teamKey] = number;
        return string.Create(CultureInfo.InvariantCulture, $"{teamKey}-{number}");
    }

    public FakeLinearIssue? FindIssue(string idOrIdentifier) =>
        Issues.Find(i => i.Id == idOrIdentifier || string.Equals(i.Identifier, idOrIdentifier, StringComparison.OrdinalIgnoreCase))
        ?? (Aliases.TryGetValue(idOrIdentifier, out var id) ? Issues.Find(i => i.Id == id) : null);

    public void Save(FakeLinearIssue issue)
    {
        Issues[Issues.FindIndex(i => i.Id == issue.Id)] = issue;
        LastWrittenIssue = issue.Id;
    }

    /// <summary>A project by its id or the slug id at the end of its url. A seeded one nobody wrote is in every team, has no lead or dates, and last changed at the fake's start.</summary>
    public FakeLinearProject? FindProject(string idOrSlug) =>
        Projects.Find(p => p.Id == idOrSlug || p.Id[..8] == idOrSlug) is not { } row
            ? null
            : WrittenProjects.GetValueOrDefault(row.Id) ?? new FakeLinearProject(row.Id, row.Name, Description: "", Lead: null, StartDate: null, TargetDate: null, [.. Teams.Select(static t => t.Key).OfType<string>()], SeededProjectAt);

    public void Save(FakeLinearProject project)
    {
        var at = Projects.FindIndex(p => p.Id == project.Id);
        var row = new LinearRow(project.Id, project.Name);
        if (at >= 0)
        {
            Projects[at] = row;
        }
        else
        {
            Projects.Add(row);
        }

        WrittenProjects[project.Id] = project;
    }

    public static LinearRow? FindRow(List<LinearRow> rows, string? name) => rows.Find(r => r.Name == name);
}
