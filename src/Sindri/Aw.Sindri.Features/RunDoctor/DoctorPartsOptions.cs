using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Features.RunDoctor;

/// <summary>Where a pass hands its rows and times on.</summary>
/// <param name="OnRow">Takes each row as soon as it and every row before it are known; null takes none.</param>
/// <param name="Timer">Takes each part's time; null takes none.</param>
internal sealed record DoctorPartsOptions(Action<DoctorCheck>? OnRow = null, IPartTimer? Timer = null)
{
    /// <summary>Gets the clock that times the limit.</summary>
    public TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>Gets where each part says that it runs; null says nothing.</summary>
    public RunningChecks? Running { get; init; }
}
