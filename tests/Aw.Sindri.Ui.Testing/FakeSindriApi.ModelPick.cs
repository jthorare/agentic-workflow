using Aw.Kernel;
using Aw.Sindri.Contracts.Sessions;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The agent of a step's next turn, of <see cref="FakeSindriApi"/>.</summary>
internal sealed partial class FakeSindriApi
{
    /// <summary>Every pick sent, in order; null for one that was taken back.</summary>
    internal List<ModelPickView?> ModelPicks { get; } = [];

    /// <summary>Refuses a pick and its cancel when set.</summary>
    internal Error? ModelPickError { get; set; }

    public Task<Result<SessionModelPickView>> PickModel(Uri api, SessionKey session, ModelPickView pick, CancellationToken cancellationToken) => Picked(pick);

    public Task<Result<SessionModelPickView>> CancelModelPick(Uri api, SessionKey session, CancellationToken cancellationToken) => Picked(pick: null);

    private Task<Result<SessionModelPickView>> Picked(ModelPickView? pick)
    {
        ModelPicks.Add(pick);
        return Task.FromResult<Result<SessionModelPickView>>(ModelPickError is { } refused ? refused : new SessionModelPickView("opus", pick));
    }
}
