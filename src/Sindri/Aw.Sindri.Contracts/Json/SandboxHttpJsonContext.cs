using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>HTTP request and response bodies for Sandbox.</summary>
[JsonSerializable(typeof(Sandbox.Http.CheckSandboxResponse))]
[JsonSerializable(typeof(Sandbox.Http.ListDenialsResponse))]
[JsonSerializable(typeof(Sandbox.Http.SandboxGhReadBody))]
[JsonSerializable(typeof(Sandbox.Http.SandboxGhReadResponse))]
public sealed partial class SandboxHttpJsonContext : JsonSerializerContext;
