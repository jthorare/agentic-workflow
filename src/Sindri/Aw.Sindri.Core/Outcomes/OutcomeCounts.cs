namespace Aw.Sindri.Core.Outcomes;

/// <summary>The units of one count (issue 5262). Eligible is always Success + Failure + Unknown + Pending.</summary>
/// <param name="Eligible">The distinct units that enrolled in the window and were not excluded.</param>
/// <param name="Success">Eligible units whose latest confirmed outcome is a success.</param>
/// <param name="Failure">Eligible units whose latest confirmed outcome is a failure.</param>
/// <param name="Unknown">Eligible units with no confirmed outcome whose horizon has passed.</param>
/// <param name="Pending">Eligible units with no confirmed outcome that are still within the horizon.</param>
/// <param name="Excluded">Enrolled units an exclusion took out. They are not eligible.</param>
/// <param name="Attempts">The distinct attempts of the eligible units. Retries raise this number and no other.</param>
/// <param name="Sessions">The distinct sessions that worked on the eligible units. A session shared by two units is one.</param>
public sealed record OutcomeCounts(int Eligible, int Success, int Failure, int Unknown, int Pending, int Excluded, int Attempts, int Sessions);
