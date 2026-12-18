using System.Text.Json.Serialization;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Infrastructure.Linear;

/// <summary>Source-generated JSON context for <see cref="FileLinearTriageStore"/> (used through AwJson.CreateOptions).</summary>
[JsonSerializable(typeof(StoredLinearTriageState))]
[JsonSerializable(typeof(LinearTriageRecord))]
[JsonSerializable(typeof(LinearTriageReceipt))]
internal sealed partial class LinearTriageJsonContext : JsonSerializerContext;
