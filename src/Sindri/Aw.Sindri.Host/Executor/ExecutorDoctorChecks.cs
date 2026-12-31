using System.Text.Json;
using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Host.Executor;

/// <summary>Doctor's 'executor' row: none while the gateway is off; turned on, ok when its server answers with the version setup installed.</summary>
/// <param name="settings">Where the marker and the server's address are.</param>
/// <param name="client">Asks the server.</param>
internal sealed class ExecutorDoctorChecks(ExecutorSettings settings, HttpClient client) : IDoctorChecks
{
    private const string Name = "executor";
    private const string BuildHeader = "executor-build";
    private const string StartFix = "aw-executor service start";

    /// <summary>The client doctor asks with: this computer only, so no proxy, no redirect and a short wait.</summary>
    internal static HttpClient LoopbackClient { get; } =
        new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(3) };

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        if (!File.Exists(settings.MarkerPath))
        {
            return [];
        }

        try
        {
            var installed = (await File.ReadAllTextAsync(settings.MarkerPath, cancellationToken).ConfigureAwait(false)).Trim();
            if (installed.Length == 0)   // the gateway before this one (#5783) left an empty marker, and this build no longer has its program
            {
                return [new DoctorCheck(Name, CheckState.Warn, "an older gateway was turned on, and this build no longer has it", "./setup.sh")];
            }

            return [await Address(cancellationToken).ConfigureAwait(false) is { } address
                ? await Ask(address, installed, cancellationToken).ConfigureAwait(false)
                : new DoctorCheck(Name, CheckState.Warn, "turned on, but not running: the first agent that needs it waits for its start", StartFix)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [new DoctorCheck(Name, CheckState.Warn, "turned on, but its files can't be read", "./setup.sh --with-executor")];
        }
    }

    private async Task<DoctorCheck> Ask(Uri address, string installed, CancellationToken cancellationToken)
    {
        var at = address.GetLeftPart(UriPartial.Authority);
        try
        {
            // No key is sent: the refusal already says that Executor is there, and which version.
            using var response = await client.PostAsync(new Uri(address, "/mcp"), content: null, cancellationToken).ConfigureAwait(false);
            var build = response.Headers.TryGetValues(BuildHeader, out var values) ? values.FirstOrDefault() : null;
            return build switch
            {
                null => new(Name, CheckState.Warn, $"{at} is answered by another program", "stop that program, or run: aw-executor service set port <free port>"),
                _ when !string.Equals(build, installed, StringComparison.Ordinal) =>
                    new(Name, CheckState.Warn, $"{at} runs version {build}, but setup installed {installed}", "aw-executor service restart"),
                _ => new(Name, CheckState.Ok, $"{at} answers, version {build}", Fix: null),
            };
        }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return new DoctorCheck(Name, CheckState.Warn, $"{at} doesn't answer", StartFix);
        }
    }

    private async Task<Uri?> Address(CancellationToken cancellationToken)
    {
        if (!File.Exists(settings.RegistrationPath))
        {
            return null;
        }

        try
        {
            using var file = JsonDocument.Parse(await File.ReadAllTextAsync(settings.RegistrationPath, cancellationToken).ConfigureAwait(false));
            return file.RootElement.ValueKind == JsonValueKind.Object
                && file.RootElement.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String
                && Uri.TryCreate(url.GetString(), UriKind.Absolute, out var address) && address.IsLoopback
                ? address
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
