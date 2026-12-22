namespace Aw.RemoteLink.Testing;

/// <summary>The builder root: A.&lt;Thing&gt;() with deterministic defaults (spec §4b.5).</summary>
public static class A
{
    /// <summary>A Computer builder: laptop, laptop.local, user joi, port 22.</summary>
    /// <returns>A new builder.</returns>
    public static ComputerBuilder Computer() => new();
}
