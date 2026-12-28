using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>What a person says is wrong, and where.</summary>
/// <param name="Sentence">The person's sentence.</param>
/// <param name="Part">The part.</param>
/// <param name="Picture">A picture that shows the page, or null.</param>
internal sealed record MarkedFault(string Sentence, MarkedPart Part, PagePicture? Picture);
