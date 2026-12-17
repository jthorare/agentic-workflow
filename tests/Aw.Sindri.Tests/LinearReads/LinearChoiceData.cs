using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Sindri.Tests.LinearReads;

/// <summary>
/// Context's stored filter choices for the made-up workspace 'acme': ENG synced, OPS picked but never synced, two projects named "Roadmap" (one in ENG and one in OPS), and an initiative over both.
/// </summary>
internal static class LinearChoiceData
{
    internal const string Viewer = "00000000-0000-4000-8000-0000000000a1";
    internal const string EngRoadmap = "00000000-0000-4000-8000-0000000000b1";
    internal const string OpsRoadmap = "00000000-0000-4000-8000-0000000000b2";
    internal const string Initiative = "00000000-0000-4000-8000-000000000071";
    internal const string EngTeam = "00000000-0000-4000-8000-0000000000e1";
    internal const string OpsTeam = "00000000-0000-4000-8000-0000000000e2";
    internal const string Down = "SND-CONTEXT-010";

    /// <summary>When the projects were last read whole: the oldest of the three parts.</summary>
    internal static DateTimeOffset ProjectsAt { get; } = At(23, 50);

    /// <summary>Everything stored, every part read whole.</summary>
    internal static LinearFilterChoices Full() => new(
        "acme",
        [Eng(), new LinearTeamLookups(TeamId: null, "OPS", [], [], [], [], Name: null, SyncedAt: null)],
        [
            new LinearLookupProject(ExternalId.From(EngRoadmap), "Roadmap", "started", ExternalId.From(Viewer), [ExternalId.From(EngTeam)]),
            new LinearLookupProject(ExternalId.From(OpsRoadmap), "Roadmap", "planned", LeadId: null, [ExternalId.From(OpsTeam)]),
        ],
        [new LinearLookupInitiative(ExternalId.From(Initiative), "Reliability", "Active", ExternalId.From(Viewer), ParentId: null, [ExternalId.From(EngRoadmap), ExternalId.From(OpsRoadmap)])],
        [Read(LinearLookupPart.Teams, At(23, 58)), Read(LinearLookupPart.Projects, ProjectsAt), Read(LinearLookupPart.Initiatives, At(23, 58))]);

    /// <summary>The same rows after the last read of the projects failed: they are the ones stored before.</summary>
    internal static LinearFilterChoices ProjectsFailed() =>
        Full() with { Parts = [Read(LinearLookupPart.Teams, At(23, 58)), new LinearLookupPartState(LinearLookupPart.Projects, ProjectsAt, Down), Read(LinearLookupPart.Initiatives, At(23, 58))] };

    /// <summary>Answers as Context's owner-only read does: a session is refused, any other caller gets <paramref name="choices"/>.</summary>
    internal static Func<ContextScope, Result<LinearFilterChoices>> OwnerOnly(LinearFilterChoices choices) => scope => scope.Caller.Kind == ContextCallerKind.Session
        ? ContextErrors.SessionsDisabled.With("the Linear filters' choices are the owner's, not an agent session's")
        : choices;

    private static LinearLookupPartState Read(LinearLookupPart part, DateTimeOffset at) => new(part, at, Code: null);

    private static LinearTeamLookups Eng() => new(
        ExternalId.From(EngTeam),
        "ENG",
        [
            new LinearLookupState(ExternalId.From("00000000-0000-4000-8000-000000000051"), "Todo", "unstarted", 1),
            new LinearLookupState(ExternalId.From("00000000-0000-4000-8000-000000000052"), "In Progress", "started", 2),
        ],
        [new LinearLookupCycle(ExternalId.From("00000000-0000-4000-8000-0000000000c1"), 14, Name: null, new DateTimeOffset(2025, 12, 29, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 12, 0, 0, 0, TimeSpan.Zero))],
        [
            new LinearLookupMember(ExternalId.From(Viewer), "Joi Example", "joi", Active: true),
            new LinearLookupMember(ExternalId.From("00000000-0000-4000-8000-0000000000a3"), "Former Member", DisplayName: null, Active: false),
        ],
        [new LinearLookupLabel(ExternalId.From("00000000-0000-4000-8000-0000000000d1"), "bug", "#eb5757")],
        "Engineering",
        At(23, 58));

    private static DateTimeOffset At(int hour, int minute) => new(2025, 12, 31, hour, minute, 0, TimeSpan.Zero);
}
