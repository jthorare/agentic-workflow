using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>HTTP request and response bodies for Jobs.</summary>
[JsonSerializable(typeof(Jobs.Http.CancelJobRequest))]
[JsonSerializable(typeof(Jobs.Http.JobList))]
[JsonSerializable(typeof(Jobs.Http.JobStartedResponse))]
[JsonSerializable(typeof(Jobs.Http.JobSummary))]
[JsonSerializable(typeof(Jobs.Http.JobView))]
[JsonSerializable(typeof(Jobs.Http.ResumeJobRequest))]
[JsonSerializable(typeof(Jobs.Http.RunContextBacktestRequest))]
[JsonSerializable(typeof(Jobs.Http.RunContextBacktestResult))]
public sealed partial class JobsHttpJsonContext : JsonSerializerContext;
