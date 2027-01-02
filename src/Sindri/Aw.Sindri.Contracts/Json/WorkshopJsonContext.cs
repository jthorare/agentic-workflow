using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Workshop.</summary>
[JsonSerializable(typeof(Workshop.ApproveWorkshopBody))]
[JsonSerializable(typeof(Workshop.StartWorkshopBody))]
[JsonSerializable(typeof(Workshop.WorkshopApprovalView))]
[JsonSerializable(typeof(Workshop.WorkshopBootstrapView))]
[JsonSerializable(typeof(Workshop.WorkshopRunList))]
[JsonSerializable(typeof(Workshop.WorkshopRunView))]
[JsonSerializable(typeof(Workshop.WorkshopView))]
[JsonSerializable(typeof(Workshop.WorkshopXrayView))]
public sealed partial class WorkshopJsonContext : JsonSerializerContext;
