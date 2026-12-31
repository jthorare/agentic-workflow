using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Jobs.</summary>
[JsonSerializable(typeof(Jobs.JobList))]
[JsonSerializable(typeof(Jobs.JobResumedView))]
[JsonSerializable(typeof(Jobs.JobView))]
public sealed partial class JobsJsonContext : JsonSerializerContext;
