using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Features.RunDoctor;

/// <summary>One part of a doctor pass that needs no other part: the name its row takes when it gives no answer, and the read that gives its rows.</summary>
/// <param name="Name">The row's name when the part hits its time limit.</param>
/// <param name="Run">Reads the part's rows.</param>
internal sealed record DoctorPart(string Name, Func<CancellationToken, ValueTask<DoctorCheck[]>> Run);

/// <summary>Where a pass hands its rows and times on.</summary>
/// <param name="OnRow">Takes each row as soon as it and every row before it are known; null takes none.</param>
/// <param name="Timer">Takes each part's time; null takes none.</param>
internal sealed record DoctorPartsOptions(Action<DoctorCheck>? OnRow = null, IPartTimer? Timer = null);

/// <summary>Runs doctor parts side by side, each with its own time limit (issue 6585: four reads of the whole map in a row took over a minute).</summary>
internal static class DoctorParts
{
    /// <summary>Runs every part at once and gives their rows in the parts' order.</summary>
    /// <param name="parts">The parts, in the order their rows are listed.</param>
    /// <param name="limit">How long one part may take; a part over it gives one warn row that says so.</param>
    /// <param name="options">Where the rows and the times go.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The rows.</returns>
    internal static ValueTask<DoctorCheck[]> Run(IReadOnlyList<DoctorPart> parts, TimeSpan limit, DoctorPartsOptions options, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
