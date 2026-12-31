using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>HTTP request and response bodies for Linear.</summary>
[JsonSerializable(typeof(Linear.Http.ChangeLinearIssueBody))]
[JsonSerializable(typeof(Linear.Http.ChangeLinearProjectBody))]
[JsonSerializable(typeof(Linear.Http.CommentLinearIssueBody))]
[JsonSerializable(typeof(Linear.Http.CommentLinearIssueResponse))]
[JsonSerializable(typeof(Linear.Http.CreateLinearProjectRequest))]
[JsonSerializable(typeof(Linear.Http.CreateLinearProjectResponse))]
[JsonSerializable(typeof(Linear.Http.GetLinearIssueResponse))]
[JsonSerializable(typeof(Linear.Http.LinearChangeApplied))]
[JsonSerializable(typeof(Linear.Http.LinearProjectChangeApplied))]
[JsonSerializable(typeof(Linear.Http.LinearProjectWriteView))]
[JsonSerializable(typeof(Linear.Http.PostLinearProjectUpdateBody))]
[JsonSerializable(typeof(Linear.Http.PostLinearProjectUpdateResponse))]
public sealed partial class LinearHttpJsonContext : JsonSerializerContext;
