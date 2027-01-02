using System.Text.Json.Serialization;
using Aw.Sindri.Cli.Commands.SetupApply;
using Aw.Sindri.Client;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Cli;

/// <summary>The types only the command line reads or writes: the endpoint record, the profile, the event stream's records, the API's problem answer and the documents its own verbs print.</summary>
[JsonSerializable(typeof(Core.Commands.CommandAccepted))]
[JsonSerializable(typeof(Core.Events.JobCancelled))]
[JsonSerializable(typeof(Core.Events.JobFinishedPublic))]
[JsonSerializable(typeof(Core.Events.JobProgress))]
[JsonSerializable(typeof(Core.Events.PublicEvent))]
[JsonSerializable(typeof(Core.Jobs.JobStartedResponse))]
[JsonSerializable(typeof(Core.Todos.TodoAccepted))]
[JsonSerializable(typeof(ApiProblem))]
[JsonSerializable(typeof(ControlEndpoint))]
[JsonSerializable(typeof(Ping))]
[JsonSerializable(typeof(SindriProfile))]
[JsonSerializable(typeof(SetupApplyDocument))]
internal sealed partial class CliJsonContext : JsonSerializerContext;
