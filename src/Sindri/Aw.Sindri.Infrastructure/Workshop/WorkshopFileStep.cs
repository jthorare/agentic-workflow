using System.Text.Json.Serialization;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>One step as the file writes it.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Kind">command or server.</param>
/// <param name="Run">The program and its arguments.</param>
/// <param name="Dir">The folder it runs in.</param>
/// <param name="Ready">A server's path that answers.</param>
/// <param name="Settings">A file with settings.</param>
/// <param name="Open">Whether its page opens.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WorkshopFileStep(string Name, WorkshopStepKind Kind, IReadOnlyList<string?> Run, string? Dir = null, string? Ready = null, string? Settings = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Open = false);
