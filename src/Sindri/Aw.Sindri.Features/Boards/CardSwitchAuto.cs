using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>What automatic limit handover and failed-switch fallback read and write (issue 5696).</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed record CardSwitchAuto(
    IBoardViewReader Views,
    IBoardLedger Ledger,
    EventFactory Events,
    IBoardCards Cards,
    ICardAutomationGate Gate,
    ICardWakes Wakes,
    ICardWakeHistory History,
    CardAgentResume Resume,
    CardOwnAgents Own,
    CardAgentProof Proof,
    CardFirstReadiness Readiness,
    ILaunchSignals Files,
    IApprovedProfile Profile,
    ITextScrubber Scrubber,
    ICodexLimits? Codex = null,
    ILaunchTerminal? Terminal = null);
