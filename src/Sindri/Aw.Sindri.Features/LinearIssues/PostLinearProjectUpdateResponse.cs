using System.Text.Json.Serialization;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>A status update that is in Linear.</summary>
/// <param name="Outcome">Always 'applied': an unknown outcome is the error SND-LINEAR-011.</param>
/// <param name="ClientId">The id the caller sent.</param>
/// <param name="Project">The project's key, 'linear:project/&lt;id&gt;'.</param>
/// <param name="Update">The update as Linear answered.</param>
/// <param name="Slow">True when the update was found only on the one re-read after Linear gave no answer.</param>
/// <param name="Warning">SND-LINEAR-013 when Linear took the update and Sindri's store did not (the next sync stores it); else the code of the ledger's error when Sindri couldn't record its event (nothing to send again); left out otherwise.</param>
internal sealed record PostLinearProjectUpdateResponse(
    string Outcome,
    string ClientId,
    string Project,
    LinearProjectUpdateView Update,
    bool Slow,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Warning = null);
