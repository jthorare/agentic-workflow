namespace Aw.Sindri.Contracts.Routes;

/// <summary>The headers the API reads and writes (API spec §6, §9): shared by the caller middleware, the CLI client and the tests.</summary>
public static class SindriHeaders
{
    /// <summary>'human', or 'session' (also the default when missing).</summary>
    public const string Caller = "X-Sindri-Caller";

    /// <summary>'1' from the CLI at an interactive terminal; honoured only with human.</summary>
    public const string Terminal = "X-Sindri-Terminal";

    /// <summary>'cli', 'ui' or 'prover': names the actor.</summary>
    public const string Client = "X-Sindri-Client";

    /// <summary>The repo a session caller is scoped to.</summary>
    public const string Repo = "X-Sindri-Repo";

    /// <summary>The launch id of a session Sindri itself started (its AW_SINDRI_LAUNCH): tells a step child from an owner-started session; a malformed id is SND-API-007, an unknown or closed launch SND-AUTH-003.</summary>
    public const string Launch = "X-Sindri-Launch";

    /// <summary>The per-start human token.</summary>
    public const string Token = "X-Sindri-Token";

    /// <summary>A launch's proof: authorizes 'session wrap''s heartbeat and exit calls for that launch (API spec §8.1; SND-AUTH-003 when it doesn't match an open launch).</summary>
    public const string LaunchSecret = "X-Sindri-Launch-Secret";

    /// <summary>On an MCP call of a scoping Step's session: the workflow instance's address, set when the agent is launched (issue 1005). Kept when MCP strips the other X-Sindri-* headers.</summary>
    public const string Instance = "X-Sindri-Instance";

    /// <summary>On an MCP call of a scoping Step's session: the Step run's token, set with <see cref="Instance"/>.</summary>
    public const string Run = "X-Sindri-Run";

    /// <summary>On a query: the ledger sequence its answer must include (read-your-writes, API spec §2.1).</summary>
    public const string After = "X-Sindri-After";

    /// <summary>The API version every response carries.</summary>
    public const string ApiVersion = "Sindri-Api-Version";

    /// <summary>'full' or 'compact': which MCP tools a listing holds, whatever the profile's surface says.</summary>
    public const string Catalog = "X-Sindri-Catalog";
}
