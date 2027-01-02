using System.Reflection;
using Aw.Hooks.Core.Errors;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol;
using Aw.Hooks.Features.Protocol.Codecs;
using Aw.Kernel.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Hooks.Host.Commands;

/// <summary>CLI router for the host hook events and 'aw-hook install'.</summary>
internal static class CommandTable
{
    private const string UsageText =
        "usage: aw-hook <event|dispatch> --provider <claude|codex|cursor|antigravity> [--sandbox] [--only <csv>] [--exclude <csv>] [--raw]\n"
        + "       aw-hook install --provider <p>[,<p>...] [--packs <csv>] [--target-dir <dir>] [--dry-run] [--uninstall]\n"
        + "events: pre-tool-use, post-tool-use, post-tool-use-failure, stop, session-start, session-end,\n"
        + "        user-prompt-submit, subagent-start, subagent-stop, permission-request, notification,\n"
        + "        teammate-idle, after-agent-response, before-mcp-execution, pre-invocation";

    private static readonly string _legacyText =
        $"error: {HooksErrors.LegacyRetired.Title}: the bash hooks it ran are gone. Unset it; to go back, "
        + $"check out an older toolkit and run ./setup.sh ({HooksErrors.LegacyRetired.Code})";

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

        if (Information(args[0]) is { } text)
        {
            await stdout.WriteLineAsync(text).ConfigureAwait(false);
            return 0;
        }

        var env = services.GetRequiredService<IHookEnvironment>();
        if (env.GetVariable("AW_HOOK_LEGACY") == "1")
        {
            await stderr.WriteLineAsync(_legacyText).ConfigureAwait(false);
            return 2;
        }

        if (string.Equals(args[0], "install", StringComparison.Ordinal))
        {
            return await InstallCommand.RunAsync(args, services, stdout, stderr).ConfigureAwait(false);
        }

        var parsed = HookFlagParser.Parse(args, env.GetVariable("AW_SANDBOX"));
        if (!parsed.IsSuccess)
        {
            await stderr.WriteLineAsync($"error: {parsed.Error.Message} ({parsed.Error.Code})").ConfigureAwait(false);
            await stderr.WriteLineAsync(UsageText).ConfigureAwait(false);
            return 2;
        }

        return await ExecuteCommandAsync(parsed.Value, services, stdin, stdout, stderr).ConfigureAwait(false);
    }

    private static string? Information(string verb) => verb switch
    {
        "help" or "--help" or "-h" => UsageText,
        "version" or "--version" => "aw-hook "
            + (typeof(CommandTable).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev"),
        _ => null,
    };

    private static async Task<int> ExecuteCommandAsync(
        HookExecutionOptions options,
        IServiceProvider services,
        TextReader stdin,
        TextWriter stdout,
        TextWriter stderr)
    {
        var rawInput = ReadStdinSafely(stdin, services, options.Provider);
        try
        {
            var scope = services.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var encoded = await InvokeServiceAsync(options, rawInput, scope.ServiceProvider).ConfigureAwait(false);
                WriteStream(stdout, encoded.Stdout);
                WriteStream(stderr, encoded.Stderr);
                return encoded.ExitCode;
            }
        }
        catch (Exception)
        {
            var failOpen = services.GetRequiredService<IFailOpenLogWriter>();
            failOpen.Write(new FailOpenRecord("aw-hook", FailOpenCauses.HandlerFault, options.Provider));
            var codec = services.GetRequiredService<ProtocolCodecRegistry>().Get(options.Provider);
            var safe = codec.EncodeFailOpen(options.Event, options.ExplicitEventName);
            WriteStream(stdout, safe.Stdout);
            WriteStream(stderr, safe.Stderr);
            return safe.ExitCode;
        }
    }

    private static async Task<EncodedHookOutput> InvokeServiceAsync(
        HookExecutionOptions options,
        string rawInput,
        IServiceProvider scopedServices)
    {
        var dispatchService = scopedServices.GetRequiredService<IService<DispatchHookRequest, EncodedHookOutput>>();
        var result = await dispatchService.Handle(
            new DispatchHookRequest(rawInput, options),
            CancellationToken.None).ConfigureAwait(false);
        return result.IsSuccess
            ? result.Value
            : scopedServices.GetRequiredService<ProtocolCodecRegistry>().Get(options.Provider)
                .EncodeFailOpen(options.Event, options.ExplicitEventName);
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
