using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed record HookRuntime(IHookEnvironment Environment, IHookState State, IProcessRunner Processes,
    IFailOpenLogWriter Log, ITextScrubber Scrubber, IHookJsonEngine Json, TimeProvider Clock);
