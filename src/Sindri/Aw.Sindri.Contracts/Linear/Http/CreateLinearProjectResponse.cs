using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Context.Http;

namespace Aw.Sindri.Contracts.Linear.Http;

/// <summary>A project that is in Linear. The Projects page shows it after the projects feed's next tick.</summary>
/// <param name="Outcome">Always 'applied': an unknown outcome is the error SND-LINEAR-011.</param>
/// <param name="ClientId">The id the caller sent.</param>
/// <param name="Project">The project as Linear answered.</param>
/// <param name="Slow">True when the project was found only on the one re-read after Linear gave no answer.</param>
/// <param name="Warning">The code of the ledger's error when Linear made the project and Sindri couldn't record its event (nothing to send again); left out otherwise.</param>
public sealed record CreateLinearProjectResponse(
    string Outcome,
    string ClientId,
    LinearProjectWriteView Project,
    bool Slow,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Warning = null);
