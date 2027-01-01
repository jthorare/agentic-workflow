using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop.Tools;

/// <summary>On-disk JSON envelope for persisted Workshop tool state and default-off 'workshop_agent_read' settings.</summary>
internal sealed record WorkshopToolsStateDocument(
    int Version,
    Dictionary<string, bool> AgentReadEnabled,
    Dictionary<string, WorkshopMapSnapshot> Maps,
    List<WorkshopEvidenceItem> Evidence,
    List<WorkshopCapsuleItem> Capsules,
    Dictionary<string, WorkshopCompareSnapshot> Comparisons,
    List<WorkshopRunOperation> Operations);
