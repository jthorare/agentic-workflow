using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A person asked for a clarification on a decision (issue 5251): recorded on it, sent nowhere; the question stays open.</summary>
/// <param name="Id">The decision's row.</param>
/// <param name="Ask">The version of the question they read.</param>
/// <param name="Text">What they want to know, scrubbed.</param>
/// <param name="By">Who asked, as the envelope's actor reads.</param>
/// <param name="At">When.</param>
public sealed record HomeDecisionClarified(HomeRowId Id, string Ask, string Text, string By, DateTimeOffset At);
