using System.Text.Json;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Kernel;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.LibraryRoots;

/// <summary>Saves a planned library edit the way 'sindri profile set' does: the edited text is read and its context section checked before the atomic write.</summary>
/// <param name="writer">Writes the plan.</param>
/// <param name="parser">Reads the edited text.</param>
/// <param name="context">Checks the context section, the library's path rules with it.</param>
internal sealed class LibraryProfileWrite(IProfileKeyWriter writer, IProfileTextParser parser, IContextEngine context)
{
    private static readonly string[] _fields = ["name", "path", "deny"];

    internal Result<LibraryRootResponse> Save(Result<ProfileKeyEdit> plan)
    {
        if (plan.IsError)
        {
            return plan.Error;
        }

        if (plan.Value.Changed && Problem(plan.Value) is { } problem)
        {
            return problem;   // nothing was written
        }

        var saved = writer.Save(plan.Value);
        return saved.IsError ? saved.Error : new LibraryRootResponse(plan.Value.Changed);
    }

    private Error? Problem(ProfileKeyEdit edit)
    {
        var loaded = parser.Parse(edit.Text, edit.Path);
        if (loaded.IsError)
        {
            return Named(loaded.Error);
        }

        var profile = loaded.Value.Profile;
        var checkedContext = context.CheckSettings(profile.Context, [.. (profile.Repos ?? []).Select(static r => new ProfileRepoEntry(r.Name, r.Path))]);
        return checkedContext.IsError ? Named(checkedContext.Error) : null;
    }

    // why: the form shows this under a field to a person, so it goes out without the profile's key path, and its last part as 'field'
    private static Error Named(Error error)
    {
        var field = Array.Find(_fields, f => error.Message.Contains($"].{f}", StringComparison.Ordinal));
        var message = error.Message;
        if (field is not null)
        {
            message = message[(message.IndexOf(": ", StringComparison.Ordinal) + 2)..];
        }
        else if (message.Contains(".vaults: lists ", StringComparison.Ordinal))
        {
            (field, message) = ("path", "a library holds at most 10 vaults (fix: remove one before adding another)");
        }

        var named = error with { Message = message };
        return field is null ? named : named.WithExtension("field", JsonSerializer.SerializeToElement(field, LibraryFieldJson.Default.String));
    }
}
