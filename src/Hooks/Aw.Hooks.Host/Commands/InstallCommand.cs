using System.Globalization;
using Aw.Hooks.Core.Errors;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Features.Install;
using Aw.Kernel;
using Aw.Kernel.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Hooks.Host.Commands;

/// <summary>'aw-hook install': binds the flags, calls the service and prints what it did. Exit 0 done, 1 an agent failed, 2 usage.</summary>
internal static class InstallCommand
{
    private const string UsageText =
        "usage: aw-hook install --provider <claude|codex|cursor|antigravity>[,...] [--packs <csv>] [--target-dir <dir>] [--dry-run] [--uninstall]";

    private const StringSplitOptions Trimmed = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;

    private static readonly string[] _switches = ["--dry-run", "--uninstall"];
    private static readonly string[] _valued = ["--provider", "--packs", "--target-dir"];

    internal static async Task<int> RunAsync(string[] args, IServiceProvider services, TextWriter stdout, TextWriter stderr)
    {
        var request = Parse(args);
        if (request.IsError)
        {
            return await FailAsync(request.Error, stderr).ConfigureAwait(false);
        }

        var scope = services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var service = scope.ServiceProvider.GetRequiredService<IService<InstallHooksRequest, InstallHooksResult>>();
            var result = await service.Handle(request.Value, CancellationToken.None).ConfigureAwait(false);
            if (result.IsError)
            {
                return await FailAsync(result.Error, stderr).ConfigureAwait(false);
            }

            return await PrintAsync(result.Value, request.Value.Providers.Count, stdout, stderr).ConfigureAwait(false);
        }
    }

    private static async Task<int> FailAsync(Error error, TextWriter stderr)
    {
        await stderr.WriteLineAsync($"error: {error.Message} ({error.Code})").ConfigureAwait(false);
        if (error.Code == HooksErrors.PartialInstallFailure.Code)
        {
            return 1;
        }

        await stderr.WriteLineAsync(UsageText).ConfigureAwait(false);
        return 2;
    }

    private static async Task<int> PrintAsync(InstallHooksResult result, int providers, TextWriter stdout, TextWriter stderr)
    {
        foreach (var line in result.Lines)
        {
            await stdout.WriteLineAsync(line).ConfigureAwait(false);
        }

        foreach (var failure in result.Failures)
        {
            await stderr.WriteLineAsync("error: " + failure).ConfigureAwait(false);
        }

        if (result.Failures.Count == 0)
        {
            return 0;
        }

        var summary = string.Create(CultureInfo.InvariantCulture,
            $"error: hooks failed for {result.Failures.Count} of {providers} agents ({HooksErrors.PartialInstallFailure.Code})");
        await stderr.WriteLineAsync(summary).ConfigureAwait(false);
        return 1;
    }

    private static Result<InstallHooksRequest> Parse(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var switches = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 1; i < args.Length; i++)
        {
            var equals = args[i].IndexOf('=', StringComparison.Ordinal);
            var flag = equals < 0 ? args[i] : args[i][..equals];
            if (equals < 0 && _switches.Contains(flag, StringComparer.Ordinal))
            {
                _ = switches.Add(flag);
                continue;
            }

            if (!_valued.Contains(flag, StringComparer.Ordinal))
            {
                return HooksErrors.InvalidArgs.With($"Unknown flag '{args[i]}'.");
            }

            var value = equals >= 0 ? args[i][(equals + 1)..] : ++i < args.Length ? args[i] : "";
            if (value.Length == 0)
            {
                return HooksErrors.InvalidArgs.With($"{flag} requires a value.");
            }

            values[flag] = value;
        }

        return Bind(values, switches);
    }

    private static Result<InstallHooksRequest> Bind(Dictionary<string, string> values, HashSet<string> switches)
    {
        var providers = new List<ProviderKind>();
        foreach (var name in values.GetValueOrDefault("--provider", "").Split(',', Trimmed))
        {
            if (!ProviderKindNames.TryParse(name, out var provider))
            {
                return HooksErrors.UnknownProviderOrEvent.With($"Unknown provider '{name}'.");
            }

            providers.Add(provider);
        }

        if (providers.Count == 0)
        {
            return HooksErrors.InvalidArgs.With("Missing required --provider <claude|codex|cursor|antigravity>.");
        }

        var target = values.GetValueOrDefault("--target-dir");
        if (target is not null && providers.Count > 1)
        {
            return HooksErrors.InvalidArgs.With("--target-dir is one agent's home, so it takes one provider.");
        }

        return new InstallHooksRequest(
            [.. providers.Distinct()],
            values.TryGetValue("--packs", out var packs) ? packs.Split(',', Trimmed) : null,
            target is null ? null : Path.GetFullPath(target),
            DryRun: switches.Contains("--dry-run"),
            Uninstall: switches.Contains("--uninstall"));
    }
}
