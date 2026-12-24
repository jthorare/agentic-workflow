using Aw.Sindri.Features.GetDigest;
using Aw.Sindri.Features.GetHomeRow;
using Aw.Sindri.Features.ListHome;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>Writes a Home decision or daily digest with its free text inside the untrusted fence: for a session caller, and for any caller that sends fence=1 (the Host registers the MCP fence behind this port, as for the boards).</summary>
internal interface IHomeFencing
{
    /// <summary>A page of Home rows as a fenced caller reads it.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The JSON answer with every row's title and fact texts fenced.</returns>
    public IResult Rows(ListHomeResponse page);

    /// <summary>The row as a fenced caller reads it.</summary>
    /// <param name="row">The row with its ask.</param>
    /// <returns>The JSON answer with the title and every text of the ask fenced.</returns>
    public IResult Decision(GetHomeRowResponse row);

    /// <summary>The daily digest as a fenced caller reads it.</summary>
    /// <param name="digest">The digest response.</param>
    /// <returns>The JSON answer with every project heading and entry title fenced.</returns>
    public IResult Digest(GetDigestResponse digest);
}
