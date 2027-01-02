using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>HTTP request and response bodies for Setup.</summary>
[JsonSerializable(typeof(Setup.Http.BuildToolkitRequest))]
[JsonSerializable(typeof(Setup.Http.CreateToolkitRequest))]
[JsonSerializable(typeof(Setup.Http.GetSetupOfflineRequest))]
[JsonSerializable(typeof(Setup.Http.GetSetupResponse))]
[JsonSerializable(typeof(Setup.Http.InitProfileRequest))]
[JsonSerializable(typeof(Setup.Http.InitProfileResponse))]
[JsonSerializable(typeof(Setup.Http.ListServicesResponse))]
[JsonSerializable(typeof(Setup.Http.ListToolkitCallsResponse))]
[JsonSerializable(typeof(Setup.Http.ListToolkitsResponse))]
[JsonSerializable(typeof(Setup.Http.PauseServiceRequest))]
[JsonSerializable(typeof(Setup.Http.PauseToolkitResponse))]
[JsonSerializable(typeof(Setup.Http.ProfileStatus))]
[JsonSerializable(typeof(Setup.Http.ResumeServiceRequest))]
[JsonSerializable(typeof(Setup.Http.ResumeToolkitResponse))]
[JsonSerializable(typeof(Setup.Http.RunServiceRequest))]
[JsonSerializable(typeof(Setup.Http.ServiceView))]
[JsonSerializable(typeof(Setup.Http.SetProfileKeyRequest))]
[JsonSerializable(typeof(Setup.Http.SetProfileKeyResponse))]
[JsonSerializable(typeof(Setup.Http.StartToolkitResponse))]
[JsonSerializable(typeof(Setup.Http.StopToolkitResponse))]
[JsonSerializable(typeof(Setup.Http.ValidateProfileRequest))]
[JsonSerializable(typeof(Setup.Http.ValidateProfileResponse))]
public sealed partial class SetupHttpJsonContext : JsonSerializerContext;
