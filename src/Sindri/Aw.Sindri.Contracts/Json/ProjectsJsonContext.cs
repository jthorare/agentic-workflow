using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Projects.</summary>
[JsonSerializable(typeof(Projects.ProjectAttach))]
[JsonSerializable(typeof(Projects.ProjectChange))]
[JsonSerializable(typeof(Projects.ProjectDetach))]
[JsonSerializable(typeof(Projects.ProjectHide))]
[JsonSerializable(typeof(Projects.ProjectLinearList))]
[JsonSerializable(typeof(Projects.ProjectList))]
[JsonSerializable(typeof(Projects.ProjectOne))]
public sealed partial class ProjectsJsonContext : JsonSerializerContext;
