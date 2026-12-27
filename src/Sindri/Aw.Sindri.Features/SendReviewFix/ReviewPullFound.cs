using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.SendReviewFix;

/// <summary>A pull request a write names, as Context holds it.</summary>
/// <param name="Slug">"owner/name".</param>
/// <param name="Link">Its link.</param>
/// <param name="Author">Who opened it.</param>
/// <param name="Login">The profile's 'review.login'.</param>
/// <param name="Profile">The approved profile.</param>
internal sealed record ReviewPullFound(string Slug, string Link, string Author, string Login, SindriProfile Profile);
