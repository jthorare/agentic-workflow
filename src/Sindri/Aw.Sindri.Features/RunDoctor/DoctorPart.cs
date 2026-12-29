using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Features.RunDoctor;

/// <summary>One part of a doctor pass that needs no other part: the name its row takes when it gives no answer, and the read that gives its rows.</summary>
/// <param name="Name">The row's name when the part hits its time limit.</param>
/// <param name="Run">Reads the part's rows.</param>
internal sealed record DoctorPart(string Name, Func<CancellationToken, ValueTask<DoctorCheck[]>> Run);
