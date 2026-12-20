using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>Starts the Centralized Mate, or replaces the one that runs (POST /sindri/mate/restart, 'sindri mate restart' and 'sindri mate attach').</summary>
internal sealed record RestartMateRequest : ICommand<MateStatus>;
