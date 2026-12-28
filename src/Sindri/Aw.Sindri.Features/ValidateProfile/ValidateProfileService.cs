using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.ValidateProfile;

internal sealed class ValidateProfileService(IProfileSource live, IContextEngine context, ModelKeyChecks? models = null, IAgentCatalog? agents = null)
    : IService<ValidateProfileRequest, ValidateProfileResponse>
{
    public async ValueTask<Result<ValidateProfileResponse>> Handle(ValidateProfileRequest request, CancellationToken cancellationToken)
    {
        var loaded = await live.Load(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        var checkedContext = Checked(loaded.Value.Profile);
        if (checkedContext.IsError)
        {
            return checkedContext.Error;   // SND-CONTEXT-001 with its key path (context spec §4)
        }

        if (await ModelProblem(loaded.Value.Profile, cancellationToken).ConfigureAwait(false) is { } badModel)
        {
            return badModel;   // SND-MODEL-001 with the nearest id (model-pick spec §8)
        }

        var matches = models is null ? [] : await models.PinMatches(loaded.Value.Profile, cancellationToken).ConfigureAwait(false);
        return new ValidateProfileResponse(loaded.Value.Hash, loaded.Value.Source) { Matches = matches.Count == 0 ? null : matches, Warnings = Warnings(loaded.Value.Profile) };
    }

    // The agent target's line and the line for a key that does nothing, when the profile has them.
    private List<string>? Warnings(SindriProfile profile)
    {
        string?[] lines = [agents is null ? null : AgentTargetWarning.For(profile.Workflow?.Agent?.Target, agents), RetiredProfileKeys.For(profile)];
        List<string> said = [.. lines.OfType<string>()];
        return said.Count == 0 ? null : said;
    }

    private async ValueTask<Error?> ModelProblem(SindriProfile profile, CancellationToken cancellationToken) =>
        models is null ? null : await models.Models(profile, cancellationToken).ConfigureAwait(false);

    /// <summary>The context section checked by the engine, and its 'repos' against the profile's repos (SND-CONTEXT-001).</summary>
    private Result<ContextSettings> Checked(SindriProfile profile) =>
        context.CheckSettings(profile.Context, [.. (profile.Repos ?? []).Select(r => new ProfileRepoEntry(r.Name, r.Path))]);
}
