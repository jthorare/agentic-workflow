namespace Aw.Sindri.Core.Events;

/// <summary>
/// The view names an event's 'invalidates' list uses (UI spec §6.7 E-15): the API resources the app re-queries when the
/// event arrives, not views.db tables. P4 and P6 add theirs.
/// </summary>
public static class ApiViews
{
    /// <summary>GET /sindri/status.</summary>
    public const string Status = "status";

    /// <summary>GET /sindri/services.</summary>
    public const string Services = "services";

    /// <summary>GET /sindri/profile.</summary>
    public const string Profile = "profile";

    /// <summary>GET /sindri/commands.</summary>
    public const string Commands = "commands";

    /// <summary>GET /sindri/queue.</summary>
    public const string Queue = "queue";

    /// <summary>GET /sindri/items.</summary>
    public const string Items = "items";

    /// <summary>GET /sindri/items/{itemId}.</summary>
    public const string Item = "item";

    /// <summary>GET /sindri/items/{itemId}/timeline.</summary>
    public const string Timeline = "timeline";

    /// <summary>GET /sindri/needs-you.</summary>
    public const string NeedsYou = "needs-you";

    /// <summary>GET /sindri/requests.</summary>
    public const string Requests = "requests";

    /// <summary>GET /sindri/decisions.</summary>
    public const string Decisions = "decisions";

    /// <summary>GET /sindri/jobs/{jobId}.</summary>
    public const string Job = "job";

    /// <summary>GET /sindri/jobs.</summary>
    public const string Jobs = "jobs";

    /// <summary>GET /sindri/context/lenses: its 'not-synced' rows name the sync job that is running.</summary>
    public const string ContextLenses = "context-lenses";

    /// <summary>GET /sindri/context/history: its 'not-synced' rows name the sync job that is running.</summary>
    public const string ContextHistory = "context-history";

    /// <summary>GET /sindri/launches/{launchId}.</summary>
    public const string Launch = "launch";

    /// <summary>GET /sindri/launch/picks.</summary>
    public const string LaunchPicks = "launch-picks";

    /// <summary>GET /sindri/launch/targets.</summary>
    public const string LaunchTargets = "launch-targets";

    /// <summary>GET /sindri/setup.</summary>
    public const string Setup = "setup";

    /// <summary>GET /sindri/workflow/recipes.</summary>
    public const string Recipes = "recipes";

    /// <summary>GET /sindri/code-index/status: the newest built index per repo.</summary>
    public const string CodeIndex = "code-index";

    /// <summary>GET /sindri/projects and GET /sindri/projects/{id}: the Projects page.</summary>
    public const string Projects = "projects";

    /// <summary>GET /sindri/home, /sindri/home/rows/{id}, /sindri/home/done and /sindri/home/rank/{id}: the Home page (home spec §8).</summary>
    public const string Home = "home";

    /// <summary>GET /sindri/boards and /sindri/boards/{id}: the boards, their cards and the open-PR radar (boards spec, D14).</summary>
    public const string Boards = "boards";

    /// <summary>Every view name.</summary>
    public static IReadOnlyList<string> All { get; } = [Status, Services, Profile, Commands, Queue, Items, Item, Timeline, NeedsYou, Requests, Decisions, Job, Jobs, ContextLenses, ContextHistory, Launch, LaunchPicks, LaunchTargets, Setup, Recipes, CodeIndex, Projects, Home, Boards];
}
