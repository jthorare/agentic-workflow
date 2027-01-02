using Aw.Sindri.Contracts.Http;
using Aw.Sindri.Contracts.Reviews.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>One design doc and what is wrong with it.</summary>
/// <param name="AsOf">How fresh the views are.</param>
/// <param name="Doc">The doc.</param>
public sealed record GetLibraryDocResponse(AsOf AsOf, LibraryDocView Doc);
