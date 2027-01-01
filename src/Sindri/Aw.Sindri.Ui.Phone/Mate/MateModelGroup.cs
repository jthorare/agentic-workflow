using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>One agent in the model picker, with its models.</summary>
/// <param name="Name">The agent's name.</param>
/// <param name="Why">Why it can't start or lists no models, or null.</param>
/// <param name="Models">What can be picked.</param>
internal sealed record MateModelGroup(string Name, string? Why, IReadOnlyList<PhoneChoice> Models);
