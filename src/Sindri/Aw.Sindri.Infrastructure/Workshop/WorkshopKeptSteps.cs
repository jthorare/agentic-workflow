using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>The steps a person said yes to.</summary>
/// <param name="Hash">Their hash, as an approval names it.</param>
/// <param name="Steps">The steps. A settings file is named, its content isn't kept.</param>
internal sealed record WorkshopKeptSteps(string Hash, IReadOnlyList<WorkshopStep> Steps);
