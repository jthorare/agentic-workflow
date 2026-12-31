using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Sandbox.</summary>
[JsonSerializable(typeof(Sandbox.AllowRequest))]
[JsonSerializable(typeof(Sandbox.AllowView))]
[JsonSerializable(typeof(Sandbox.DenialEntryView))]
[JsonSerializable(typeof(Sandbox.DenialLaunchView))]
[JsonSerializable(typeof(Sandbox.DenialOverflowView))]
[JsonSerializable(typeof(Sandbox.DenialsView))]
[JsonSerializable(typeof(Sandbox.LaunchCredentialsView))]
[JsonSerializable(typeof(Sandbox.LaunchEndView))]
[JsonSerializable(typeof(Sandbox.LaunchSandboxView))]
[JsonSerializable(typeof(Sandbox.SandboxBlockerLineView))]
[JsonSerializable(typeof(Sandbox.SandboxCheckView))]
[JsonSerializable(typeof(Sandbox.SandboxLearnView))]
[JsonSerializable(typeof(Sandbox.SandboxLimitsView))]
[JsonSerializable(typeof(Sandbox.SandboxMemoryView))]
[JsonSerializable(typeof(Sandbox.SandboxResumeRowView))]
[JsonSerializable(typeof(Sandbox.SandboxStatusView))]
[JsonSerializable(typeof(Sandbox.SessionSandboxView))]
[JsonSerializable(typeof(Sandbox.StepLimitView))]
[JsonSerializable(typeof(Sandbox.WaitingForSlotView))]
public sealed partial class SandboxJsonContext : JsonSerializerContext;
