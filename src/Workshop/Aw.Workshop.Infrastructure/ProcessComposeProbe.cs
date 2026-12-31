using System.Globalization;
using Aw.Kernel;
using Aw.Workshop.Core;

namespace Aw.Workshop.Infrastructure;

/// <summary>Parses and validates a process-compose 'readiness_probe' block.</summary>
internal static class ProcessComposeProbe
{
    private const long DefaultPeriodSeconds = 10;
    private const long DefaultFailureThreshold = 3;
    private const long MaxProbeNumber = 86_400;

    private static readonly string[] _probeKeys =
        ["http_get", "initial_delay_seconds", "period_seconds", "timeout_seconds", "success_threshold", "failure_threshold"];

    private static readonly string[] _httpGetKeys = ["host", "scheme", "path", "port"];
    private static readonly HashSet<string> _allowedHosts = new(StringComparer.Ordinal) { string.Empty, "127.0.0.1", "localhost" };
    private static readonly HashSet<string> _allowedSchemes = new(StringComparer.Ordinal) { string.Empty, "http" };

    /// <summary>Reads 'readiness_probe' and returns the ready path and total ready timeout.</summary>
    internal static Result<(string ReadyPath, TimeSpan ReadyTimeout)> Read(StrictYamlNode probe, string who, string portVar)
    {
        if (ProcessComposeParser.OnlyKeys(probe, who + ", readiness_probe,", _probeKeys) is { } keyErr)
        {
            return keyErr;
        }

        var get = probe.Field("http_get");
        if (get is null)
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"{who} needs http_get in its readiness_probe.");
        }

        var readyPath = ReadHttpGet(get, who + ", http_get,", portVar);
        if (readyPath.IsError)
        {
            return readyPath.Error;
        }

        if (ValidatePositiveOptional(probe, "timeout_seconds", who) is { } timeoutErr)
        {
            return timeoutErr;
        }

        if (ValidatePositiveOptional(probe, "success_threshold", who) is { } successErr)
        {
            return successErr;
        }

        var timeout = ReadTimeout(probe, who);
        return timeout.IsError ? timeout.Error : (readyPath.Value, timeout.Value);
    }

    private static Error? ValidatePositiveOptional(StrictYamlNode map, string key, string who)
    {
        var text = ProcessComposeParser.TextOf(map, key, who);
        if (text.IsError)
        {
            return text.Error;
        }

        if (text.Value.Length == 0)
        {
            return null;
        }

        return long.TryParse(text.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed is >= 1 and <= MaxProbeNumber
            ? null
            : WorkshopErrors.WorkshopFileInvalid.With(
                string.Create(CultureInfo.InvariantCulture,
                    $"{who} has {key}: {text.Value}, which isn't a positive number of at most {MaxProbeNumber}."));
    }

    private static Result<string> ReadHttpGet(StrictYamlNode get, string at, string portVar)
    {
        if (ProcessComposeParser.OnlyKeys(get, at, _httpGetKeys) is { } keyErr)
        {
            return keyErr;
        }

        if (ValidateHostAndScheme(get, at) is { } netErr)
        {
            return netErr;
        }

        if (ValidatePort(get, at, portVar) is { } portErr)
        {
            return portErr;
        }

        var path = ProcessComposeParser.Plain(get, "path", at);
        if (path.IsError)
        {
            return path.Error;
        }

        return path.Value.Length == 0 ? "/" : path.Value;
    }

    private static Error? ValidateHostAndScheme(StrictYamlNode get, string at)
    {
        var host = ProcessComposeParser.TextOf(get, "host", at);
        if (host.IsError)
        {
            return host.Error;
        }

        if (!_allowedHosts.Contains(host.Value))
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"{at} has host '{host.Value}', but Workshop only probes 127.0.0.1 or localhost.");
        }

        var scheme = ProcessComposeParser.TextOf(get, "scheme", at);
        if (scheme.IsError)
        {
            return scheme.Error;
        }

        return _allowedSchemes.Contains(scheme.Value)
            ? null
            : WorkshopErrors.WorkshopFileInvalid.With($"{at} has scheme '{scheme.Value}', but Workshop only probes over http.");
    }

    private static Error? ValidatePort(StrictYamlNode get, string at, string portVar)
    {
        var rawPort = ProcessComposeParser.TextOf(get, "port", at);
        if (rawPort.IsError)
        {
            return rawPort.Error;
        }

        var normalized = ProcessComposePorts.WithPorts(rawPort.Value, at);
        if (normalized.IsError)
        {
            return normalized.Error;
        }

        var expected = "${" + portVar + "}";
        return string.Equals(normalized.Value, expected, StringComparison.Ordinal)
            ? null
            : WorkshopErrors.WorkshopFileInvalid.With(
                $"{at} has port '{rawPort.Value}', but Workshop assigns each server's port. Write \"${{{portVar}:-<default port>}}\".");
    }

    private static Result<TimeSpan> ReadTimeout(StrictYamlNode probe, string who)
    {
        var initial = ReadNumber(probe, "initial_delay_seconds", 0, who);
        if (initial.IsError)
        {
            return initial.Error;
        }

        var period = ReadNumber(probe, "period_seconds", DefaultPeriodSeconds, who);
        if (period.IsError)
        {
            return period.Error;
        }

        var failure = ReadNumber(probe, "failure_threshold", DefaultFailureThreshold, who);
        if (failure.IsError)
        {
            return failure.Error;
        }

        return TimeSpan.FromSeconds(initial.Value + (period.Value * failure.Value));
    }

    private static Result<long> ReadNumber(StrictYamlNode map, string key, long fallback, string who)
    {
        var text = ProcessComposeParser.TextOf(map, key, who);
        if (text.IsError)
        {
            return text.Error;
        }

        if (text.Value.Length == 0)
        {
            return fallback;
        }

        return long.TryParse(text.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed <= MaxProbeNumber
            ? parsed
            : WorkshopErrors.WorkshopFileInvalid.With(
                string.Create(CultureInfo.InvariantCulture,
                    $"{who} has {key}: {text.Value}, which isn't a number of at most {MaxProbeNumber}."));
    }
}
