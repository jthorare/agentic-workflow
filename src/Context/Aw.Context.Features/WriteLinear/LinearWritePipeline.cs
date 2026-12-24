using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Linear;
using Aw.Kernel;

namespace Aw.Context.Features.WriteLinear;

/// <summary>Shared caller, settings, live-read and lost-answer re-read helpers for <see cref="ContextLinearWrites"/> and <see cref="ContextLinearProjectWrites"/>.</summary>
internal static class LinearWritePipeline
{
    /// <summary>Refuses agent sessions and reads the profile's context settings.</summary>
    internal static Result<ContextSettings> Read(ContextScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return scope.Caller.Kind == ContextCallerKind.Session
            ? ContextErrors.SessionsDisabled.With("Linear writes are the owner's, not an agent session's")
            : SettingsReader.Read(scope.Settings);
    }

    /// <summary>Refuses agent sessions and reads the profile's Linear settings.</summary>
    internal static Result<LinearSettings> Settings(ContextScope scope)
    {
        var settings = Read(scope);
        if (settings.IsError)
        {
            return settings.Error;
        }

        return settings.Value.Linear is { } linear
            ? linear
            : ContextErrors.SourceNotConfigured.With("context.sources.linear: not configured, so there is no Linear to write to");
    }

    /// <summary>Maps a live-read answer: SourceUnavailable becomes SND-LINEAR-010, null becomes SND-LINEAR-005.</summary>
    internal static Result<T> Resolve<T>(Result<T?> read, string missing)
        where T : class
    {
        if (read.IsError)
        {
            return read.Error.Code == ContextErrors.SourceUnavailable.Code ? LinearHubErrors.Unreachable.With(read.Error.Message) : read.Error;
        }

        return read.Value ?? (Result<T>)LinearHubErrors.IssueNotFound.With(missing);
    }

    /// <summary>Reads Linear settings for the caller, then resolves one live record.</summary>
    internal static async ValueTask<Result<T>> Live<T>(ContextScope scope, Func<LinearSettings, ValueTask<Result<T?>>> read, string missing)
        where T : class
    {
        var settings = Settings(scope);
        return settings.IsError ? settings.Error : Resolve(await read(settings.Value).ConfigureAwait(false), missing);
    }

    // why: a refusal of a repeated client id (SND-LINEAR-015) may mean the first send landed, so it goes through the re-read too, and the refusal stands when nothing is found (#2223)
    internal static async ValueTask<Result<LinearWriteLanding<T>>> Landed<T>(Result<T> sent, bool byClientId, Func<ValueTask<T?>> reread)
        where T : class
    {
        if (sent.IsSuccess)
        {
            return new LinearWriteLanding<T>(sent.Value, FoundOnReread: false);
        }

        var noAnswer = sent.Error.Code == LinearHubErrors.NoAnswer.Code;
        if (!noAnswer && !(byClientId && sent.Error.Code == LinearHubErrors.Rejected.Code))
        {
            return sent.Error;
        }

        var found = await reread().ConfigureAwait(false);
        return found is null && !noAnswer ? sent.Error : new LinearWriteLanding<T>(found, FoundOnReread: found is not null);
    }
}
