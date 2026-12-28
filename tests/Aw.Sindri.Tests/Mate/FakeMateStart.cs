using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>A start report the test sets itself.</summary>
internal sealed class FakeMateStart : IMateStartReport
{
    public bool Awaited { get; init; }

    public bool Reported { get; set; }

    public bool Started() => !Awaited || Reported;
}
