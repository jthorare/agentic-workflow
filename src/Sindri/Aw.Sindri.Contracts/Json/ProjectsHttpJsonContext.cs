using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>HTTP request and response bodies for Projects.</summary>
[JsonSerializable(typeof(Projects.Http.AddRepoRequest))]
[JsonSerializable(typeof(Projects.Http.AddedRepo))]
[JsonSerializable(typeof(Projects.Http.AttachProjectRequest))]
[JsonSerializable(typeof(Projects.Http.ChangeProjectBody))]
[JsonSerializable(typeof(Projects.Http.CreateWorktreeRequest))]
[JsonSerializable(typeof(Projects.Http.DetachProjectBody))]
[JsonSerializable(typeof(Projects.Http.GetProjectResponse))]
[JsonSerializable(typeof(Projects.Http.GetRepoStatusRequest))]
[JsonSerializable(typeof(Projects.Http.GetRepoStatusResponse))]
[JsonSerializable(typeof(Projects.Http.HideProjectRequest))]
[JsonSerializable(typeof(Projects.Http.ListProjectsResponse))]
[JsonSerializable(typeof(Projects.Http.ListWorktreesResponse))]
[JsonSerializable(typeof(Projects.Http.OnboardRepoRequest))]
[JsonSerializable(typeof(Projects.Http.OnboardedRepo))]
[JsonSerializable(typeof(Projects.Http.ProjectAccepted))]
[JsonSerializable(typeof(Projects.Http.RemovedManagedWorktree))]
[JsonSerializable(typeof(Projects.Http.RepoScanEnd))]
[JsonSerializable(typeof(Projects.Http.RepoScanRow))]
[JsonSerializable(typeof(Projects.Http.SweepWorktreesRequest))]
[JsonSerializable(typeof(Projects.Http.SweepWorktreesResponse))]
[JsonSerializable(typeof(Projects.Http.WorktreeView))]
public sealed partial class ProjectsHttpJsonContext : JsonSerializerContext;
