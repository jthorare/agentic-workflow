using Aw.Sindri.Core.Usage;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A provider's figure as the test gives it.</summary>
internal sealed class FakeUsageLimitReader(string provider, params UsageWindow[] windows) : IUsageLimitReader
{
    public DateTimeOffset ObservedAt { get; init; } = DateTimeOffset.UnixEpoch;

    public UsageLimitState State { get; init; } = UsageLimitState.Ok;

    public ProviderUsageLimit Read() => new(provider, State, State == UsageLimitState.Ok ? ObservedAt : null, windows);
}
