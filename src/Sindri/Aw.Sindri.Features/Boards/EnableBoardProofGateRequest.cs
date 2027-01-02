using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Puts the proof gate on a board. It only switches things on: a rule left out stays as it is, and 'board settings' switches one off.</summary>
/// <param name="Board">The board.</param>
/// <param name="AutoMergeProven">Let a workflow merge a card that is proven and needs no look.</param>
/// <param name="RequireSweeps">The board closes only with both sweep cards proven.</param>
/// <param name="RequireLiveAppPack">The board closes only with pictures of the running app.</param>
/// <param name="ProofRunner">The board's proof command, or null to keep the one it has.</param>
internal sealed record EnableBoardProofGateRequest(string Board, bool AutoMergeProven = false, bool RequireSweeps = false, bool RequireLiveAppPack = false,
    ProofRunnerConfig? ProofRunner = null) : ICommand<EnableBoardProofGateResponse>;
