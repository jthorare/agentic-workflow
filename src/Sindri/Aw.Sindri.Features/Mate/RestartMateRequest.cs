using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>Starts the Centralized Mate, or replaces the one that runs (POST /sindri/mate/restart, 'sindri mate restart' and 'sindri mate attach').</summary>
/// <param name="OnlyIfStopped">A start that must never replace (issue 5668, '?onlyIfStopped=true'): a Mate that is there is answered as it stands.</param>
/// <param name="Fresh">True to begin a new conversation on purpose; false resumes the last one when it can be (issue 5966).</param>
internal sealed record RestartMateRequest(bool OnlyIfStopped = false, bool Fresh = false) : ICommand<MateStatus>;
