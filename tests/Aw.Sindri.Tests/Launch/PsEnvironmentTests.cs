using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

[Lane(TestLane.Unit)]
public sealed class PsEnvironmentTests
{
    private const string Plain = "  11 dotnet build\n  12 claude why does AW_SINDRI_LAUNCH=LCH-a stay\n  13 node x.js\n  14 bash\n";

    [Fact]
    public void Only_an_entry_behind_the_command_line_counts()
    {
        const string shown = "  11 dotnet build HOME=/h AW_SINDRI_LAUNCH=LCH-a\n"
            + "  12 claude why does AW_SINDRI_LAUNCH=LCH-a stay HOME=/h AW_SINDRI_LAUNCH=LCH-b\n"   // a prompt that names the launch
            + "  13 node x.js AW_SINDRI_LAUNCH=LCH-ab LANG=C\n"                                      // another value that starts the same
            + "  14 bash\n"
            + "  15 node y.js AW_SINDRI_LAUNCH=LCH-a\n";                                            // gone from the second read

        Expect.Sequence([11], PsEnvironment.StartedWith("AW_SINDRI_LAUNCH", "LCH-a", shown, Plain).Order());
    }
}
