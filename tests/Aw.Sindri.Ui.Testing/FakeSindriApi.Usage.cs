using Aw.Kernel;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The usage limits of <see cref="FakeSindriApi"/>.</summary>
internal sealed partial class FakeSindriApi
{
    /// <summary>Gets or sets what UsageLimits answers.</summary>
    public UsageLimitsView Limits { get; set; } = new([]);

    public Task<Result<UsageLimitsView>> UsageLimits(Uri api, CancellationToken cancellationToken) => Task.FromResult<Result<UsageLimitsView>>(Limits);
}
