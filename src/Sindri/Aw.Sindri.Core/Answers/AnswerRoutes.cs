using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.TerminalDelivery;

namespace Aw.Sindri.Core.Answers;

/// <summary>The two places an answer can go.</summary>
/// <param name="Workflow">Delivers an 'ask_owner' answer to the run's workflow.</param>
/// <param name="Session">Types an agent's answer into the session that asked.</param>
public sealed record AnswerRoutes(IGraphRunAnswerer Workflow, ICardReplyTerminal Session);
