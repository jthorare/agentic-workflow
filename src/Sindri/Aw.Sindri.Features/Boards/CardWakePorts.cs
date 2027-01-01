using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the delivery reads and writes.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed record CardWakePorts(ICardWakes Wakes, ICardWakeHistory History, IBoardCards Cards, ILaunchSignals Files,
    CardTerminal Terminal, CardBriefing? Briefing = null, CardAgentSwitch? Switches = null);
