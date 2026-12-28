using Aw.Kernel;
using Aw.Sindri.Ui.Api.Instructions;

namespace Aw.Sindri.Ui.Api;

/// <summary>The owner's standing instructions (<see cref="ISindriApi"/>, continued).</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/instructions: the general text, and <paramref name="board"/>'s when one is named. An older Sindri answers a bare 404.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">The board id, or null.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The texts, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<StandingTextsView>> StandingInstructions(Uri api, string? board, CancellationToken cancellationToken);

    /// <summary>POST /sindri/instructions: replaces one text. Sindri takes it from the person only (SND-AUTH-002 otherwise).</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The text and the board.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What is stored, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<StandingTextSaved>> SetStandingInstructions(Uri api, StandingTextBody body, CancellationToken cancellationToken);
}
