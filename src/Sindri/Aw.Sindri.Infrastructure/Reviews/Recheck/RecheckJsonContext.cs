using System.Text.Json.Serialization;
using Aw.Sindri.Core.Reviews.Recheck;

namespace Aw.Sindri.Infrastructure.Reviews.Recheck;

/// <summary>JSON for the recheck slot files.</summary>
[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(RecheckSlot))]
internal sealed partial class RecheckJsonContext : JsonSerializerContext;
