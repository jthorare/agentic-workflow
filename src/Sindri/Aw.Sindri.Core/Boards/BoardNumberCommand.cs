using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>Only the fields cancellation pairing needs. Historical class names and numbers are irrelevant to this read.</summary>
public sealed record BoardNumberCommand(ActionId Command, string Caller, CommandOutcome Outcome);
