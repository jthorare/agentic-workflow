using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Features.InitProfile;
using Aw.Sindri.Features.RunDoctor;
using Aw.Sindri.Features.SetProfileKey;
using Aw.Sindri.Features.ValidateProfile;

namespace Aw.Sindri.Host.Commands;

/// <summary>The profile verbs and the doctor: the server's own handlers, read in this process, so they work while no control plane runs.</summary>
/// <param name="output">Where the verbs write.</param>
/// <param name="scope">The scope they resolve their handlers from.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal; the default asks the console. Only a terminal gets doctor's 'still going' lines.</param>
internal sealed class LocalVerbs(Output output, IServiceProvider scope, Func<bool>? stdoutIsTerminal = null)
{
    internal async Task<int> Validate(bool json, CancellationToken ct)
    {
        var valid = await scope.GetRequiredService<IService<ValidateProfileRequest, ValidateProfileResponse>>().Handle(new ValidateProfileRequest(),
            ct).ConfigureAwait(false);
        if (valid.IsError)
        {
            return await output.Error(valid.Error).ConfigureAwait(false);
        }

        return json
            ? await output.Json(valid.Value, 0).ConfigureAwait(false)
            : await output.Text(
                $"Profile valid: {valid.Value.Source}\nhash {valid.Value.Hash.Value}\n"
                + $"{string.Concat((valid.Value.Matches ?? []).Select(static l => l + "\n"))}"
                + $"{string.Concat((valid.Value.Warnings ?? []).Select(static l => "warning: " + l + "\n"))}", 0).ConfigureAwait(false);
    }

    /// <summary>'profile init [--json]': writes the default profile when none exists and says what comes next; local, like validate. It never replaces a file.</summary>
    internal async Task<int> InitProfile(bool json, CancellationToken ct)
    {
        var written = await scope.GetRequiredService<IService<InitProfileRequest, InitProfileResponse>>().Handle(new InitProfileRequest(),
            ct).ConfigureAwait(false);
        if (written.IsError)
        {
            return await output.Error(written.Error).ConfigureAwait(false);
        }

        return json
            ? await output.Json(written.Value, 0).ConfigureAwait(false)
            : await output.Text($"Profile written: {written.Value.Path}\nnext: sindri repo add <path>\n", 0).ConfigureAwait(false);
    }

    /// <summary>
    /// 'profile set &lt;key&gt; &lt;value&gt; [--json]': sets one scalar key of the live profile in place; the edit is live at once; local, like init. A person and an agent session may both run it.
    /// Exit 0 set or unchanged, 1 an invalid key or value or a layout it won't edit (nothing written), 2 the file can't be read or written.
    /// </summary>
    internal async Task<int> SetProfileKey(string key, string value, bool json, CancellationToken ct)
    {
        var set = await scope.GetRequiredService<IService<SetProfileKeyRequest, SetProfileKeyResponse>>().Handle(new SetProfileKeyRequest(key,
            value), ct).ConfigureAwait(false);
        if (set.IsError)
        {
            var code = await output.Error(set.Error).ConfigureAwait(false);
            return IsProfileFileError(set.Error) ? code : 1;
        }

        var done = set.Value;
        return json
            ? await output.Json(done, 0).ConfigureAwait(false)
            : await output.Text(done.Changed
                ? $"set {done.Key} = {done.Value} in {done.Path}\n"
                : $"{done.Key} is already {done.Value} in {done.Path}: unchanged\n", 0).ConfigureAwait(false);
    }

    internal async Task<int> Doctor(bool json, CancellationToken ct, Func<CancellationToken, ValueTask<IReadOnlyList<DoctorCheck>>>? harnesses = null)
    {
        var clock = scope.GetRequiredService<TimeProvider>();
        var running = new RunningChecks(clock);
        // only a person at a terminal reads what is still going (issue 6585)
        using var screen = !json && (stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected) ? new DoctorScreen(output, running, clock) : null;
        var request = new RunDoctorRequest
        {
            OnRow = json ? null : screen is null ? Print : screen.Row,   // text: each row prints as its check finishes (#3390)
            Running = running,
            Harnesses = harnesses,   // the pinned harness probe's lines (engine spec §6.2), in the same parallel pass (#3390)
        };
        var report = (await scope.GetRequiredService<IService<RunDoctorRequest, RunDoctorResponse>>().Handle(request, ct).ConfigureAwait(false)).Value;
        return json
            ? await output.Json(report, report.ExitCode).ConfigureAwait(false)
            : report.ExitCode;

        void Print(DoctorCheck row)
        {
            output.Out.Write(DoctorText.Line(row));
            output.Out.Flush();
        }
    }

    // No profile, a profile that can't be read, or one that can't be written: exit 2 (the file), not 1 (the key or value).
    private static bool IsProfileFileError(Kernel.Error error) =>
        string.Equals(error.Code, SindriErrors.ProfileMissing.Code, StringComparison.Ordinal)
        || string.Equals(error.Code, SindriErrors.ProfileUnreadable.Code, StringComparison.Ordinal)
        || string.Equals(error.Code, SindriErrors.ProfileUnwritable.Code, StringComparison.Ordinal);
}
