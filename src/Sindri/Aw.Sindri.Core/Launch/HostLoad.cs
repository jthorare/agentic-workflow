namespace Aw.Sindri.Core.Launch;

/// <summary>How busy this computer is. A number that can't be read is null, and then it holds nothing.</summary>
/// <param name="FreeMemory">The bytes a new process can get without swapping.</param>
/// <param name="SwapOutPerSecond">The bytes written to swap each second. Not the swap in use: that stays high for hours after the memory is free again.</param>
/// <param name="LoadPercent">The one-minute load average in percent of the CPUs.</param>
/// <param name="HeavyWaiting">The builds and tests that wait for a slot the whole computer shares.</param>
public sealed record HostLoad(long? FreeMemory = null, long? SwapOutPerSecond = null, int? LoadPercent = null, int HeavyWaiting = 0);
