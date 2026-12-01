using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects.Sources;

namespace Aw.Sindri.Core.Events;

/// <summary>The 'project.led.noted' payload (projects page spec §5.1, owner q158): the owner wrote, replaced or cleared the notes on a Linear project they lead, which has no 'project.attached' row to carry them, or set its typed sources (#4509). It shares the hide row's version with 'project.hidden'.</summary>
/// <param name="CommandId">The command that did it.</param>
/// <param name="Linear">The led Linear project ('linear:project/&lt;id&gt;').</param>
/// <param name="Notes">The notes after this change (at most 16,384 characters), or null when there are none: a change that leaves the notes alone carries the notes the card had.</param>
/// <param name="Version">The card's version after this change: the same counter 'project.hidden' moves, so a led project never noted or hidden is at 0 and the first of either is 1.</param>
/// <param name="Branches">The new whole list of typed branch and branch-prefix sources (#4509), or null to keep the card's; null on events written before it.</param>
/// <param name="Items">The new whole list of typed work-item ids (#4509), or null to keep the card's.</param>
public sealed record ProjectLedNoted(
    CommandId CommandId,
    string Linear,
    string? Notes,
    long Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<BranchSource>? Branches = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Items = null);
