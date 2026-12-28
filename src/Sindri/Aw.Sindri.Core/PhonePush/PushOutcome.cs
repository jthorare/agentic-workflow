namespace Aw.Sindri.Core.PhonePush;

/// <summary>What came of one send.</summary>
/// <param name="Result">What happened.</param>
/// <param name="Reason">Apple's reason word, or ours, when it didn't get through; never an address.</param>
/// <param name="GoneSince">When Apple found the address dead; an address the phone gave after this is still good.</param>
public sealed record PushOutcome(PushResult Result, string? Reason = null, DateTimeOffset? GoneSince = null);
