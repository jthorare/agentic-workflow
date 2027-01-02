using SandboxGhReadResponse = Aw.Sindri.Contracts.Sandbox.Http.SandboxGhReadResponse;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Host.Sandbox;

internal sealed record SandboxGhReadRequest(LaunchId Launch, LaunchSecret Secret, IReadOnlyList<string> Args, string? WorkingDirectory)
    : ICommand<SandboxGhReadResponse>;
