namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>The shape of a node parsed by <see cref="StrictYamlReader"/>.</summary>
internal enum StrictYamlKind
{
    /// <summary>A scalar text value.</summary>
    Scalar,

    /// <summary>An ordered mapping of string keys to nodes.</summary>
    Map,

    /// <summary>An ordered sequence of nodes.</summary>
    List,
}
