using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>What a person says is wrong, and where.</summary>
/// <param name="Sentence">The person's sentence.</param>
/// <param name="Details">Where it is, as the person saw and maybe changed it (<see cref="FaultText.Details"/>).</param>
/// <param name="Picture">The picture that goes along, or null.</param>
internal sealed record MarkedFault(string Sentence, string Details, PagePicture? Picture);
