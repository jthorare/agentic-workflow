using Aw.Kernel;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Features.ExpireProofImages;

/// <summary>The 'proof-images-expire' built-in service: once a day it deletes the screenshots of proofs older than 30 days and keeps their texts. It runs without a profile entry.</summary>
/// <param name="images">The screenshots.</param>
/// <param name="time">The clock.</param>
internal sealed class ExpireProofImagesService(IProofImages images, TimeProvider time) : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Deletes proof screenshots older than 30 days. The before and after values stay.";

    /// <summary>How long a screenshot is kept.</summary>
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    private readonly IProofImages _images = images;
    private readonly TimeProvider _time = time;

    /// <summary>Gets the service's name in the schedule ('proof-images-expire').</summary>
    internal static ServiceName ServiceId { get; } = ServiceName.From("proof-images-expire");

    /// <summary>Gets the daily backstop the scheduler uses without a profile entry.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromDays(1)), Description);

    /// <inheritdoc/>
    public ServiceName Identity() => ServiceId;

    /// <inheritdoc/>
    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        var deleted = await _images.DeleteBefore(_time.GetUtcNow() - Retention, cancellationToken).ConfigureAwait(false);
        return deleted.IsError ? deleted.Error : deleted.Value > 0 ? ScheduledResult.Worked : ScheduledResult.Quiet;
    }
}
