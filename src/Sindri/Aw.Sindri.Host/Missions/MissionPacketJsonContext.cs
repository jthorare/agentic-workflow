using System.Text.Json.Serialization;
using Aw.Packets.Core.Model;

namespace Aw.Sindri.Host.Missions;

[JsonSerializable(typeof(TaskPlan))]
[JsonSerializable(typeof(MissionFile))]
[JsonSerializable(typeof(MissionDecisionsFile))]
internal sealed partial class MissionPacketJsonContext : JsonSerializerContext;
