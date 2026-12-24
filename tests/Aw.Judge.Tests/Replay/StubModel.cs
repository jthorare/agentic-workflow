namespace Aw.Judge.Tests.Replay;

/// <summary>What a stubbed model answers for a case no pre-rule settles.</summary>
/// <param name="Decision">The decision.</param>
/// <param name="Confidence">Its confidence.</param>
internal sealed record StubModel(string Decision, double Confidence);
