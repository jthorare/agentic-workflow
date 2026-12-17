using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-HOME-002: no Home row has that id (home spec §10); answered with HTTP 404.</summary>
    public static readonly ErrorDefinition HomeNotFound = new("SND-HOME-002", ErrorKind.NotFound, "No such Home row.");

    /// <summary>SND-HOME-017: the decision is already answered, or its question stopped waiting (issue 5251).</summary>
    public static readonly ErrorDefinition HomeDecisionClosed = new("SND-HOME-017", ErrorKind.Conflict, "That decision is already closed.");

    /// <summary>SND-HOME-018: a newer question took the place of the one the person saw (issue 5251).</summary>
    public static readonly ErrorDefinition HomeAskSuperseded = new("SND-HOME-018", ErrorKind.Conflict, "A newer question took this one's place.");

    /// <summary>The Home codes (home spec §10), for <see cref="All"/>.</summary>
    private static ErrorDefinition[] EveryHome() =>
        [HomeNotFound, HomeDecisionClosed, HomeAskSuperseded];
}
