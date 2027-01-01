using System.Reflection;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol;
using Aw.Hooks.Features.Protocol.Codecs;
using Aw.Kernel.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Hooks.Host.Commands;

/// <summary>CLI router for all 14 host hook events and the PR 1–2 'aw-hook exec' bridge.</summary>
internal static class CommandTable
{
    private const string UsageText =
        "usage: aw-hook <event|dispatch> --provider <claude|codex|cursor|antigravity> [--sandbox] [--only <csv>] [--exclude <csv>] [--raw]\n"
        + "       aw-hook hook-run aw:<name> <script> [args...]\n"
        + "       aw-hook exec --provider <p> [--event <e>] [--raw] <script> [args...] [# aw:<id>]\n"
        + "events: pre-tool-use, post-tool-use, post-tool-use-failure, stop, session-start, session-end,\n"
        + "        user-prompt-submit, subagent-start, subagent-stop, permission-request, notification,\n"
        + "        teammate-idle, after-agent-response, before-mcp-execution, pre-invocation";

    internal static async Task<int> RunAsync(
        string[] args,
        IServiceProvider services,
        TextReader stdin,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (args.Length == 0)
        {
            await stderr.WriteLineAsync(UsageText).ConfigureAwait(false);
            return 2;
        }

        if (string.Equals(args[0], "help", StringComparison.Ordinal)
            || string.Equals(args[0], "--help", StringComparison.Ordinal)
            || string.Equals(args[0], "-h", StringComparison.Ordinal))
        {
            await stdout.WriteLineAsync(UsageText).ConfigureAwait(false);
            return 0;
        }

        if (string.Equals(args[0], "version", StringComparison.Ordinal)
            || string.Equals(args[0], "--version", StringComparison.Ordinal))
        {
            var version = typeof(CommandTable).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";
            await stdout.WriteLineAsync($"aw-hook {version}").ConfigureAwait(false);
            return 0;
        }

        var env = services.GetRequiredService<IHookEnvironment>();
        var parsed = HookFlagParser.Parse(args, env.GetVariable("AW_SANDBOX"));
        if (!parsed.IsSuccess)
        {
            await stderr.WriteLineAsync($"error: {parsed.Error.Message} ({parsed.Error.Code})").ConfigureAwait(false);
            await stderr.WriteLineAsync(UsageText).ConfigureAwait(false);
            return 2;
        }

        return await ExecuteCommandAsync(parsed.Value, services, stdin, stdout, stderr).ConfigureAwait(false);
    }

    private static async Task<int> ExecuteCommandAsync(
        ParsedHookCommand command,
        IServiceProvider services,
        TextReader stdin,
        TextWriter stdout,
        TextWriter stderr)
    {
        var rawInput = ReadStdinSafely(stdin, services, command.Options.Provider);
        try
        {
            var scope = services.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var encoded = await InvokeServiceAsync(command, rawInput, scope.ServiceProvider).ConfigureAwait(false);
                if (command.Options.CostWrapper)
                {
                    await stdout.WriteAsync(encoded.Stdout).ConfigureAwait(false);
                    await stderr.WriteAsync(encoded.Stderr).ConfigureAwait(false);
                    return encoded.ExitCode;
                }

                WriteStream(stdout, encoded.Stdout);
                WriteStream(stderr, encoded.Stderr);
                return encoded.ExitCode;
            }
        }
        catch (Exception)
        {
            var failOpen = services.GetRequiredService<IFailOpenLogWriter>();
            failOpen.Write(new FailOpenRecord("aw-hook", FailOpenCauses.HandlerFault, command.Options.Provider));
            var codec = services.GetRequiredService<ProtocolCodecRegistry>().Get(command.Options.Provider);
            var safe = codec.EncodeFailOpen(command.Options.Event, command.Options.ExplicitEventName);
            WriteStream(stdout, safe.Stdout);
            WriteStream(stderr, safe.Stderr);
            return safe.ExitCode;
        }
    }

    private static async Task<EncodedHookOutput> InvokeServiceAsync(
        ParsedHookCommand command,
        string rawInput,
        IServiceProvider scopedServices)
    {
        if (command.IsExec)
        {
            var execService = scopedServices.GetRequiredService<IService<ExecHookRequest, EncodedHookOutput>>();
            var execResult = await execService.Handle(
                new ExecHookRequest(rawInput, command.Options, command.ScriptPath ?? string.Empty, command.ScriptArguments),
                CancellationToken.None).ConfigureAwait(false);
            return execResult.IsSuccess
                ? execResult.Value
                : scopedServices.GetRequiredService<ProtocolCodecRegistry>().Get(command.Options.Provider)
                    .EncodeFailOpen(command.Options.Event, command.Options.ExplicitEventName);
        }

        var dispatchService = scopedServices.GetRequiredService<IService<DispatchHookRequest, EncodedHookOutput>>();
        var result = await dispatchService.Handle(
            new DispatchHookRequest(rawInput, command.Options),
            CancellationToken.None).ConfigureAwait(false);
        return result.IsSuccess
            ? result.Value
            : scopedServices.GetRequiredService<ProtocolCodecRegistry>().Get(command.Options.Provider)
                .EncodeFailOpen(command.Options.Event, command.Options.ExplicitEventName);
    }

    private static string ReadStdinSafely(TextReader stdin, IServiceProvider services, ProviderKind provider)
    {
        try
        {
            return stdin.ReadToEnd();
        }
        catch (Exception)
        {
            services.GetRequiredService<IFailOpenLogWriter>()
                .Write(new FailOpenRecord("aw-hook", FailOpenCauses.StdinUnreadable, provider));
            return string.Empty;
        }
    }

    private static void WriteStream(TextWriter writer, string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        if (text.EndsWith('\n'))
        {
            writer.Write(text);
        }
        else
        {
            writer.WriteLine(text);
        }
    }
}
